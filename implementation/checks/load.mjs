import { parseArgs } from 'node:util';
import { setTimeout as wait } from 'node:timers/promises';
import { admit, api, command, control, events, fakeGroup, openEvents, publish, read, register, results,
  runtime, save, schedule, start, submit, testSpec, until } from './platform-api.mjs';

const { values } = parseArgs({ options: {
  'sessions': { type: 'string', default: '2' },
  'students-per-session': { type: 'string', default: '10' },
  'independent': { type: 'string', default: '10' },
  'interval-seconds': { type: 'string', default: '50' },
  'setup-parallel': { type: 'string', default: '12' },
  'request-parallel': { type: 'string', default: '256' },
  'rounds': { type: 'string', default: '2' }
} });
function count(name, minimum) {
  const value = Number(values[name]);
  if (!Number.isSafeInteger(value) || value < minimum) throw new Error(`Invalid --${name}: expected integer ≥ ${minimum}`);
  return value;
}
const managedCount = count('sessions', 1);
const studentsPerSession = count('students-per-session', 1);
const independentCount = count('independent', 0);
const interval = count('interval-seconds', 1) * 1000;
const parallelism = count('setup-parallel', 1);
const requestParallelism = count('request-parallel', 1);
const rounds = count('rounds', 2);
const errors = [];
const saveSamples = [];
const sseSamples = [];
const streams = new Map();
const allClients = [];
const activeSessions = [];
const controlWindow = new Map();

async function processLimit(entries, limit, handler) {
  let index = 0;
  await Promise.all(Array.from({ length: Math.min(limit, entries.length) }, async () => {
    while (index < entries.length) {
      const current = entries[index++];
      await handler(current);
    }
  }));
}

function describe(error) {
  const code = error.cause?.code;
  return code ? `${error.message} (${code})` : error.message;
}

function stats(samples) {
  const sorted = [...samples].sort((a, b) => a - b);
  const at = p => sorted.length ? Number(sorted[Math.ceil(sorted.length * p) - 1].toFixed(2)) : null;
  return { count: sorted.length, p50Ms: at(.5), p95Ms: at(.95), p99Ms: at(.99), maxMs: at(1) };
}

async function makeSession(token, spec, testId, group, index, enabled, amount) {
  const clients = Array.from({ length: amount }, (_, n) => ({
    label: `${enabled ? 'm' : 'i'}${index}_${n}`, enabled, group, acknowledged: new Map()
  }));
  // Assignment validates the roster. Populate the group before creating the session.
  await processLimit(clients, parallelism, async client => {
    client.account = await register('Student', client.label, group);
  });
  const { sessionId } = await schedule(token, testId, group, `Нагрузочная сессия ${index}`);
  for (const client of clients) client.sessionId = sessionId;
  activeSessions.push({ sessionId, spec, clients, enabled });
  allClients.push(...clients);
}

const setupStart = performance.now();
const teacher = await register('Teacher', 'load');
const managedSpec = testSpec('SharedAndControlled', 'нагрузка', { questions: rounds });
const independentSpec = testSpec('FreeNavigation', 'параллельная нагрузка', { questions: rounds });
const { testId: managedVersion } = await publish(teacher.token, managedSpec);
const { testId: independentVersion } = independentCount > 0
  ? await publish(teacher.token, independentSpec) : { testId: undefined };
for (let index = 0; index < managedCount; index++) {
  await makeSession(teacher.token, managedSpec, managedVersion, fakeGroup(), index, true, studentsPerSession);
}
if (independentVersion) await makeSession(teacher.token, independentSpec, independentVersion, fakeGroup(), managedCount, false, independentCount);

for (const session of activeSessions) {
  await command(teacher.token, session.sessionId, 'start');
}
await processLimit(activeSessions, parallelism, async session => {
  await until('load roster', async () => {
    const state = await runtime(teacher.token, session.sessionId);
    return state.participants?.length >= session.clients.filter(c => c.account).length
      && ['Ready', 'Running'].includes(state.status);
  }, 120000);
  if (session.enabled) {
    const { run } = await control(teacher.token, session.sessionId, 'runs');
    if (!/^\d{6}$/.test(run?.joinCode) || run.currentPosition !== -1) {
      throw new Error(`Managed session ${session.sessionId} did not enter the waiting room`);
    }
    for (const client of session.clients) client.code = run.joinCode;
  }
});

async function connect(client) {
  const controller = new AbortController();
  const handshakeTimeout = setTimeout(() => controller.abort(new Error('SSE handshake timeout')), 30000);
  try {
    const reader = await openEvents(client.account.token, client.sessionId, controller.signal);
    streams.set(client.label, controller);
    void (async () => {
      try {
        for await (const event of events(reader)) {
          const window = controlWindow.get(client.sessionId);
          if (window && event.stateVersion >= window.version && client.observedRound !== window.round) {
            client.observedRound = window.round;
            sseSamples.push(performance.now() - window.since);
          }
        }
      } catch (error) {
        if (!controller.signal.aborted) errors.push(`SSE ${client.label}: ${describe(error)}`);
      }
    })();
  } catch (error) {
    controller.abort();
    throw error;
  } finally { clearTimeout(handshakeTimeout); }
}

try {
  await processLimit(allClients.filter(client => client.account), parallelism, async client => {
    try {
      if (client.enabled) await admit(client.account.token, client.code, client.sessionId);
      await connect(client);
    } catch (error) { errors.push(`join ${client.label}: ${describe(error)}`); }
  });
  await processLimit(activeSessions.filter(item => item.enabled), parallelism, async item => {
    await control(teacher.token, item.sessionId, 'current-question', { position: 0 });
  });
  await processLimit(allClients.filter(client => streams.has(client.label)), parallelism, async client => {
    try {
      const token = client.account.token;
      await until(`load admission ${client.label}`, async () => (await runtime(token, client.sessionId)).canStart, 45000);
      client.attempt = await start(token, client.sessionId);
    } catch (error) { errors.push(`start ${client.label}: ${describe(error)}`); }
  });
  const started = allClients.filter(client => client.attempt).length;
  const connections = streams.size;
  const managedConnections = allClients.filter(client => client.enabled && streams.has(client.label)).length;
  const setupMs = Math.round(performance.now() - setupStart);

  for (let round = 0; round < rounds; round++) {
    if (round > 0) {
      await wait(interval);
      await Promise.all(activeSessions.filter(item => item.enabled).map(async item => {
        try {
          const previous = (await runtime(teacher.token, item.sessionId)).stateVersion;
          controlWindow.set(item.sessionId, { version: previous + 1, since: performance.now(), round });
          await control(teacher.token, item.sessionId, 'current-question', { position: round });
        } catch (error) { errors.push(`switch ${item.sessionId}/${round}: ${describe(error)}`); }
      }));
    }
    await processLimit(allClients.filter(client => client.attempt), requestParallelism, async client => {
      const token = client.account.token;
      const attemptId = client.attempt.attemptId;
      try {
        if (!client.enabled && round > 0) {
          await api(`test-taking/attempts/${attemptId}/position`, { token, method: 'PUT', body: { position: round } });
        }
        const attempt = await read(token, attemptId);
        const question = attempt.questions.find(entry => entry.position === round);
        if (!question) throw new Error(`Question ${round} unavailable`);
        const response = question.answerPresentation.choices[0].id;
        const before = performance.now();
        await save(token, attemptId, question.questionId, response);
        saveSamples.push(performance.now() - before);
        client.acknowledged.set(question.questionId, response);
      } catch (error) { errors.push(`save ${client.label}/${round}: ${describe(error)}`); }
    });
  }
  // Queue a burst of submissions while the SSE connections remain open.
  const outstanding = allClients.filter(client => client.attempt);
  await processLimit(outstanding, requestParallelism, async client => {
    try { await submit(client.account.token, client.attempt.attemptId); }
    catch (error) { errors.push(`submit ${client.label}: ${describe(error)}`); }
  });
  for (const item of activeSessions) {
    try { await command(teacher.token, item.sessionId, 'finish'); }
    catch (error) { errors.push(`finish ${item.sessionId}: ${describe(error)}`); }
  }

  // Inspect the immutable submission used for automatic grading, including earlier
  // managed questions that the live student's DTO is not allowed to expose.
  const lost = new Set();
  const verified = new Set();
  await processLimit(outstanding, parallelism * 2, async client => {
    const attemptId = client.attempt.attemptId;
    try {
      const card = await until('grade snapshot', () => api(`grading/attempts/${attemptId}/grading`, { token: teacher.token }), 90000);
      for (const [questionId, answer] of client.acknowledged) {
        const key = `${attemptId}/${questionId}`;
        verified.add(key);
        if (card.questions.find(question => question.questionId === questionId)?.studentAnswer !== answer) lost.add(key);
      }
    } catch (error) { errors.push(`verify ${client.label}: ${describe(error)}`); }
  });
  await processLimit(activeSessions, parallelism, async item => {
    try { await until('load finalization', async () => (await results(teacher.token, item.sessionId)).finalized, 60000); }
    catch (error) { errors.push(`finalize ${item.sessionId}: ${describe(error)}`); }
  });
  const missedSse = managedConnections * (rounds - 1) - sseSamples.length;
  console.log(JSON.stringify({
    requested: { controlledSessions: managedCount, studentsPerSession, independent: independentCount, rounds,
      intervalSeconds: interval / 1000, requestParallelism },
    activeAttempts: started, sseConnections: connections, managedSseConnections: managedConnections, setupMs, save: stats(saveSamples), sse: stats(sseSamples),
    missingSse: missedSse, acknowledgedAnswers: saveSamples.length, verifiedAnswers: verified.size,
    lostAcknowledgedAnswers: lost.size, totalErrors: errors.length, sampleErrors: errors.slice(0, 15)
  }, null, 2));
  if (errors.length || lost.size || missedSse || started !== allClients.length || connections !== started || verified.size !== saveSamples.length) process.exitCode = 1;
} finally {
  for (const controller of streams.values()) controller.abort();
}
