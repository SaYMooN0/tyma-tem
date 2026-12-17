import assert from 'node:assert/strict';
import { request } from 'node:http';
import { randomUUID } from 'node:crypto';
import { setTimeout as wait } from 'node:timers/promises';
import { parseArgs } from 'node:util';
import { admit, api, command, control, events, fakeGroup, openEvents, origin, publish, register, results,
  runtime, submit, testSpec, until } from './platform-api.mjs';
import { Metrics, log, now, passed } from './controlled-metrics.mjs';
import { answerDigest, begin, checkQuestion, inspect, ladder, random, recordAnswer, refreshToken, show } from './controlled-questions.mjs';

const { values } = parseArgs({ options: {
  from: { type: 'string', default: '1' }, to: { type: 'string' },
  rounds: { type: 'string' }, questions: { type: 'string' },
  seed: { type: 'string', default: '42' },
  'setup-parallel': { type: 'string', default: '12' },
  'renew-on-save': { type: 'boolean', default: false },
  'native-http': { type: 'boolean', default: false },
  preload: { type: 'boolean', default: false },
  'stop-on-failure': { type: 'boolean', default: false }
} });
const { preload } = values;
const renewOnSave = values['renew-on-save'];
assert(!renewOnSave || preload, '--renew-on-save requires --preload');
const nativeHttp = values['native-http'];
const base = new URL(origin);
assert(['127.0.0.1', 'localhost', '[::1]'].includes(base.hostname) && base.protocol === 'http:',
  'Run the generator against the local isolated HTTP lab only');
const from = Number(values.from);
const to = Number(values.to ?? from);
const rounds = Number(values.rounds ?? (from === to ? 6 : 3));
const parallel = Number(values['setup-parallel']);
const seed = Number(values.seed);
assert(Number.isInteger(from) && Number.isInteger(to) && from > 0 && to >= from && to <= ladder.length, 'invalid stage range');
assert(Number.isInteger(rounds) && rounds >= 1 && rounds * (to - from + 1) <= 99, 'allow at most 99 measured switches per test');
assert(Number.isSafeInteger(parallel) && parallel > 0 && parallel <= 512, 'invalid setup parallelism');
assert(Number.isSafeInteger(seed), 'invalid seed');
const plan = ladder.slice(from - 1, to);
// A faster teacher may open another question while the slowest room is
// finishing its last measured interval. Reserve additional slots for these
// switches and for admission ramps, subject to the 100-question domain limit.
const reserve = plan.at(-1).sessions === 1 ? 0 : 4 * plan.length + Math.ceil(rounds * plan.length / 4);
const questions = Number(values.questions ?? Math.min(100, 1 + rounds * plan.length + reserve));
assert(Number.isInteger(questions) && questions > rounds * plan.length && questions <= 100, 'insufficient questions or >100');

async function pool(items, action) {
  let next = 0;
  let failure;
  await Promise.all(Array.from({ length: Math.min(items.length, parallel) }, async () => {
    while (!failure && next < items.length) {
      try { await action(items[next++]); }
      catch (error) { failure = error; }
    }
  }));
  if (failure) throw failure;
}

let phase = new Metrics();
let requests = 0;
const originalFetch = globalThis.fetch;
// Discrete JSON calls can avoid the cost of constructing Web Streams for every
// heartbeat. Keep SSE on the same streaming client and validate every response.
function jsonRequest(url, { method, headers, signal, body }) {
  return new Promise((resolve, reject) => {
    const req = request(url, { method, headers, signal }, res => {
      let text = '';
      res.setEncoding('utf8');
      res.on('data', chunk => { text += chunk; });
      res.on('error', reject);
      res.on('end', () => resolve({
        status: res.statusCode, ok: res.statusCode >= 200 && res.statusCode < 300, text: () => text
      }));
    });
    req.on('error', reject);
    req.end(body);
  });
}
// Count every HTTP request including the internal calls and polling in platform-api.
globalThis.fetch = async (url, options) => {
  const metrics = phase;
  metrics.request();
  requests++;
  if (preload && url.endsWith('/events')) url += '?preload=true';
  try {
    const response = nativeHttp && !url.includes('/events')
      ? await jsonRequest(url, options) : await originalFetch(url, options);
    metrics.response(response.status);
    return response;
  } catch (error) {
    metrics.response('network');
    throw error;
  }
};

const streams = new Set();
const clients = [];
const rooms = [];
const controllers = [];
const history = [];
let stopping = false;
let fatal;
let release;
let previousTick = now();
const timer = setInterval(() => {
  const t = now();
  phase.sample('timerLag', Math.max(0, t - previousTick - 100));
  previousTick = t;
}, 100);

function onEvent(turn, client, event, received) {
  if (!turn || !client.attempt || client.first > turn.position || event.stateVersion < turn.version
    || client.last === turn.position || event.presence) return;
  const position = event.unlock?.position ?? event.run?.currentPosition;
  if (position != null && position !== turn.position) return;
  if (position == null && turn.early) {
    // A bare frame can arrive before the control response. Wait for the
    // committed version to distinguish it from unrelated maintenance events.
    turn.early.set(client, { event, received });
    return;
  }
  client.last = turn.position;
  turn.metrics.sample('sse', received - turn.since);
  turn.metrics.background('answer', client.id, () => answer(client, turn, event));
}

async function connect(room, client) {
  const socket = new AbortController();
  const timeout = setTimeout(() => socket.abort(), 30000);
  try {
    const reader = await openEvents(client.token, room.sessionId, socket.signal);
    streams.add(socket);
    void (async () => {
      try {
        for await (const event of events(reader)) {
          onEvent(room.turn, client, event, now());
        }
        if (!socket.signal.aborted) phase.fail('sse', new Error('unexpected EOF'), client.id);
      } catch (error) {
        if (!socket.signal.aborted) phase.fail('sse', error, client.id);
      } finally {
        streams.delete(socket);
        if (!socket.signal.aborted && !stopping) {
          phase.background('reconnect', client.id, async () => {
            await wait(500);
            if (!stopping) await connect(room, client);
          });
        }
      }
    })();
  } finally { clearTimeout(timeout); }
}

async function prepareRoom(index, size) {
  const group = fakeGroup();
  const { token } = await register('Teacher', 't' + index);
  const spec = testSpec('SharedAndControlled', 'нагрузка ' + index, { questions });
  const { testId } = await publish(token, spec);
  const roster = Array.from({ length: size }, (_, i) => ({
    id: 's' + index + '_' + i, index: i, pageInstanceId: randomUUID(), sequence: 0, acknowledged: new Map(),
    rnd: random(seed + index * 100000 + i * 8191)
  }));
  await pool(roster, async client => {
    const account = await register('Student', client.id, group);
    client.token = account.token;
    client.studentId = account.user.userId;
  });
  const { sessionId } = await api('sessions/sessions', { token, method: 'POST', body: {
    name: 'Нагрузка ' + index, testId, groupIds: [group], studentIds: [], maxAttempts: 1,
    start: { mode: 'Manual' }, end: { mode: 'Manual' }, monitoringEnabled: true, obfuscationEnabled: true
  } });
  log({ type: 'prepared', index, sessionId, size });
  return { index, token, sessionId, roster, spec, rnd: random(seed + index * 991), active: 0, position: -1 };
}

async function openRoom(room) {
  const { sessionId, token, roster } = room;
  await command(token, sessionId, 'start');
  room.open = true;
  await until('roster', async () => {
    const view = await runtime(token, sessionId);
    return view.participants?.length === roster.length && ['Ready', 'Running'].includes(view.status);
  }, 120000);
  const { run } = await control(token, sessionId, 'runs');
  room.code = run.joinCode;
}

function scheduleRenewal(client) {
  if (!renewOnSave) {
    client.refreshAt = now() + 100000 + client.index * 67;
    return;
  }
  client.renewAt = now() + 70000 + client.renewRnd() * 65000;
  client.refreshAt = now() + 145000 + client.renewRnd() * 10000;
}

async function activate({ sessions, size }) {
  const selected = rooms.slice(0, sessions);
  const fresh = selected.filter(room => !room.open);
  await pool(fresh, openRoom);
  const joining = selected.flatMap(room => room.roster.slice(room.active, size).map(client => ({ room, client })));
  await pool(joining, async ({ room, client }) => {
    await admit(client.token, room.code, room.sessionId);
    await connect(room, client);
  });
  await pool(fresh, async room => {
    const view = await control(room.token, room.sessionId, 'current-question', { position: 0 });
    room.position = 0;
    room.version = view.stateVersion;
  });
  await pool(joining, async ({ room, client }) => {
    // A teacher can advance while start is in flight. Count this client from
    // the next command only, so no SSE event before admission is required.
    client.joinPosition = room.confirmed ?? 0;
    client.attempt = await phase.measure('join', () => begin(room, client, preload));
    client.first = room.position + 1;
    client.renewRnd = random(seed + room.index * 1337 + client.index * 15485863);
    scheduleRenewal(client);
    clients.push(client);
    room.active++;
    client.timer = setInterval(() => phase.background('presence', client.id, () => presence(client)), 4000);
    await presence(client);
  });
  assert.equal(clients.length, size * sessions);
  assert.equal(new Set(clients.map(c => c.attempt.attemptId)).size, clients.length);
  return fresh;
}

async function presence(client) {
  if (preload && now() >= client.refreshAt) {
    await phase.measure('refresh', () => refreshToken(client));
    scheduleRenewal(client);
  }
  const { monitoringToken: token, attemptId } = client.attempt;
  await phase.measure('presence', () => api('monitoring/attempts/' + attemptId + '/presence', {
    method: 'POST', token, body: { pageInstanceId: client.pageInstanceId, sequence: ++client.sequence, visible: true, focused: true }
  }));
}

async function monitor(client, turn) {
  const { monitoringToken: token, attemptId } = client.attempt;
  const event = { eventId: randomUUID(), pageInstanceId: client.pageInstanceId, sequence: turn.position,
    occurredAt: new Date().toISOString(), questionId: turn.question.questionId,
    signal: { type: 'text_selected', region: 'test', characterCount: 6 } };
  const ack = await turn.metrics.measure('monitor', () => api('monitoring/attempts/' + attemptId + '/monitoring-events', {
    method: 'POST', token, body: { events: [event] }
  }));
  assert(ack.acknowledgedEventIds.includes(event.eventId));
}

async function answer(client, turn, event) {
  const { metrics, since, position, interval } = turn;
  const due = since + 150 + client.rnd() * (interval - 400);
  const shown = await show(client, turn, event);
  const choices = checkQuestion(shown, position, turn.question);
  metrics.sample('question', now() - since);
  if ((client.index + position) % 10 === 0) metrics.background('monitor', client.id, () => monitor(client, turn));
  const delay = due - now();
  if (delay > 0) await wait(delay);
  if (now() >= since + interval) throw new Error('question arrived too late to answer');
  const response = choices[(client.index + position) % 4 === 0 ? 1 : 0].id;
  const renew = renewOnSave && now() >= client.renewAt;
  const receipt = await metrics.measure('save', () => recordAnswer(client, shown.questionId, response, renew));
  if (renew) {
    if (!receipt.monitoringToken) metrics.fail('renew', new Error('missing monitoring token'), client.id);
    else {
      client.attempt.monitoringToken = receipt.monitoringToken;
      scheduleRenewal(client);
      metrics.renewed = (metrics.renewed ?? 0) + 1;
    }
  }
  phase.savedInWindow++;
  metrics.verification.acknowledged++;
  client.acknowledged.set(shown.questionId, { answer: response, totals: metrics.verification });
}

async function switchQuestion(room, metrics) {
  const position = ++room.position;
  if (position >= questions) throw new Error('test exhausted: use fewer rounds or a shorter stage range');
  const interval = metrics.minimum + Math.floor(room.rnd() * 2001);
  const since = now();
  room.turn = { metrics, interval, since, position, early: new Map(), version: room.version + 1, question: room.spec.questions[position] };
  metrics.expected += room.active;
  metrics.switches.push({ room: room.index, position, interval, active: room.active, offsetMs: Math.round(since - metrics.started) });
  const view = await metrics.measure('control', () => control(room.token, room.sessionId, 'current-question', { position }));
  assert.equal(view.run.currentPosition, position);
  const early = room.turn.early;
  room.turn.early = undefined;
  room.turn.version = view.stateVersion;
  for (const [client, { event, received }] of early) onEvent(room.turn, client, event, received);
  room.version = view.stateVersion;
  room.confirmed = position;
  await wait(Math.max(0, since + interval - now()));
  room.turn = undefined;
}

async function teach(room, delay) {
  if (delay) await wait(delay);
  while (!stopping) {
    const current = phase;
    const turn = switchQuestion(room, current);
    current.windows.add(turn);
    try { await turn; }
    finally { current.windows.delete(turn); }
    if (!current.remaining || current !== phase) continue;
    if (--current.remaining[room.index] === 0 && --current.unfinished === 0) {
      release();
      await wait(0); // Let the coordinator open the next phase.
    } else if (current.stage === to && current.remaining[room.index] <= 0 && room.position + 1 >= questions) {
      return; // A short final test can finish at different times in each room.
    }
  }
}

function stop(error) {
  fatal ??= error;
  stopping = true;
  release?.();
}

function nextPhase(type, target) {
  phase.stop();
  const previous = phase;
  previous.streams = streams.size;
  previous.students = clients.length;
  previous.late = clients.filter(client => client.joinPosition > 0).length;
  phase = new Metrics();
  phase.minimum = target?.minimum;
  phase.type = type;
  phase.stage = target?.stage;
  return previous;
}

async function report(metrics) {
  await metrics.drain();
  const result = {
    type: metrics.type, stage: metrics.stage, students: metrics.students, streams: metrics.streams,
    late: metrics.late, renewed: metrics.renewed ?? 0, ...metrics.report()
  };
  if (result.type === 'stage') result.withinTargets = passed(result);
  log(result);
  history.push({ type: metrics.type, stage: metrics.stage, totals: metrics.verification, result });
  return result;
}

async function run() {
  log({ type: 'start', origin, from, to, questions, rounds, preload, nativeHttp, renewOnSave, seed, parallel, node: process.version });
  phase.type = 'setup';
  phase.stage = from;
  const target = plan.at(-1);
  for (let i = 0; i < target.sessions; i++) rooms.push(await prepareRoom(i, target.size));
  for (const stage of plan) {
    const fresh = await activate(stage);
    if (fatal) break;
    const ramp = nextPhase('stage', stage);
    // Keep active teachers moving during admission of the next cohort.
    const loggedRamp = report(ramp);
    phase.remaining = Array(stage.sessions).fill(rounds);
    phase.unfinished = stage.sessions;
    log({ type: 'stage-start', ...stage, students: clients.length, streams: streams.size });
    const done = new Promise(resolve => { release = resolve; });
    for (const room of fresh) {
      const stagger = room.index === 0 ? 0 : Math.floor(room.rnd() * stage.minimum);
      controllers.push(teach(room, stagger).catch(stop));
    }
    await done;
    if (stage.stage === to || fatal) stopping = true;
    const current = stopping ? nextPhase('tail', stage) : nextPhase('ramp', ladder[stage.stage]);
    await loggedRamp;
    const result = await report(current);
    if (fatal || (values['stop-on-failure'] && !result.withinTargets)) break;
  }
}

async function verify() {
  const active = rooms.filter(room => room.open);
  const summary = { graded: 0, wrongGrades: 0, unexpectedAnswers: 0, checked: 0 };
  await pool(clients, async client => {
    try { await phase.measure('submit', () => submit(client.token, client.attempt.attemptId)); }
    catch (error) { phase.fail('submit', error, client.id); }
  });
  await pool(active, async room => {
    const { token, sessionId } = room;
    try {
      await command(token, sessionId, 'finish');
      const sheet = await until('graded ' + room.index, async () => {
        const view = await results(token, sessionId);
        return view.finalized && view.participants.filter(row => row.status === 'Graded').length >= room.active && view;
      }, 180000);
      room.rows = new Map(sheet.participants.map(row => [row.studentId, row]));
    } catch (error) { phase.fail('finish', error, room.index); }
  });
  await pool(active.flatMap(room => room.roster.filter(c => c.attempt).map(client => ({ room, client }))), async ({ room, client }) => {
    const { attemptId } = client.attempt;
    try {
      const card = await phase.measure('card', () => api('grading/attempts/' + attemptId + '/grading', { token: room.token }));
      const { valid, unexpected } = inspect(client, room.spec, card, room.rows?.get(client.studentId));
      summary.checked++;
      summary.unexpectedAnswers += unexpected;
      if (valid) summary.graded++;
      else summary.wrongGrades++;
    } catch (error) { phase.fail('verify', error, client.id); }
  });
  const byPhase = history.filter(h => h.type === 'stage' || h.totals.acknowledged)
    .map(({ type, stage, totals }) => ({ type, stage, ...totals }));
  const sum = name => byPhase.reduce((n, item) => n + item[name], 0);
  const acknowledged = sum('acknowledged');
  const verified = sum('verified');
  const lost = sum('lost');
  return { ...summary, byPhase, acknowledged, verified, lost, unverified: acknowledged - verified - lost,
    answersSha256: answerDigest(clients) };
}

try {
  try { await run(); }
  catch (error) { stop(error); }
  stopping = true;
  await Promise.all(controllers);
  for (const client of clients) clearInterval(client.timer);
  await report(nextPhase('finish'));
  if (fatal) log({ type: 'fatal', message: fatal.message, stack: fatal.stack, totalRequests: requests });
  const verification = await verify();
  phase.stop();
  log({ type: 'finish', ...phase.report(), ...verification, totalRequests: requests, attempts: clients.length });
  if (fatal || phase.errors || verification.lost || verification.unverified || verification.unexpectedAnswers
    || verification.graded !== clients.length || history.some(({ result }) => result.withinTargets === false
      || result.missingSaves || result.errors)) process.exitCode = 1;
} finally {
  clearInterval(timer);
  for (const client of clients) clearInterval(client.timer);
  for (const stream of streams) stream.abort();
  globalThis.fetch = originalFetch;
}
