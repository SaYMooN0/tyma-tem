import assert from 'node:assert/strict';
import { createDecipheriv, createHash, randomUUID } from 'node:crypto';
import { api, read, save, start } from './platform-api.mjs';
import { now } from './controlled-metrics.mjs';

export const ladder = [
  [1, 50], [2, 50], [3, 50], [3, 75], [4, 75], [5, 75], [5, 100], [5, 125],
  [6, 125], [7, 125], [7, 150], [10, 150], [10, 200], [10, 200],
  [12, 200], [15, 200], [20, 200], [25, 200], [30, 200], [35, 200], [40, 200], [40, 250], [40, 300]
].map(([sessions, size], i) => ({ stage: i + 1, sessions, size, minimum: i >= 13 ? 2000 : 3000 }));

export function random(seed) {
  let state = seed >>> 0;
  return () => (state = (Math.imul(state, 1664525) + 1013904223) >>> 0) / 2 ** 32;
}

const bytes = value => Buffer.from(value, 'base64');
const decode = value => bytes(value).toString('utf8');

export function unlockQuestion(attempt, unlock, position) {
  assert(unlock?.attemptId === attempt.attemptId && unlock.position === position, 'wrong unlock scope');
  assert(unlock.expectedAnswer == null && unlock.explanation == null, 'solution in unlock');
  const data = bytes(attempt.preload[position]);
  const cipher = createDecipheriv('aes-256-gcm', bytes(unlock.key), data.subarray(0, 12));
  cipher.setAuthTag(data.subarray(-16));
  cipher.setAAD(Buffer.from(attempt.attemptId + ':' + position));
  const plain = Buffer.concat([cipher.update(data.subarray(12, -16)), cipher.final()]);
  return JSON.parse(plain.toString('utf8'));
}

export function checkQuestion(shown, position, original) {
  assert(shown && shown.questionId === original.questionId && shown.position === position, 'wrong or missing question');
  assert.equal(decode(shown.content), original.content);
  assert(shown.expectedAnswer == null && shown.explanation == null && shown.gradingRule == null, 'solution in question');
  const choices = shown.answerPresentation.choices;
  assert.equal(choices.length, original.choices.length);
  for (const [i, choice] of choices.entries()) {
    assert.equal(choice.id, original.choices[i].id);
    assert.equal(decode(choice.text), original.choices[i].text);
  }
  return choices;
}

function checkEnvelope(attempt, total) {
  assert(Array.isArray(attempt.preload) && attempt.preload.length === total, 'preload count mismatch');
  assert(attempt.questions.length === 0, 'questions exposed outside encrypted envelope');
}

export async function begin(room, client, preload) {
  const { sessionId } = room;
  const attempt = preload
    ? await api('test-taking/attempts/start?preload=true', { token: client.token, method: 'POST', body: { sessionId }, key: randomUUID() })
    : await start(client.token, sessionId);
  assert(attempt.monitoringToken && attempt.obfuscationEnabled);
  const position = attempt.currentPosition;
  const spec = room.spec.questions;
  assert(position >= 0 && position <= room.position && position >= client.joinPosition, 'invalid entry position');
  if (preload) checkEnvelope(attempt, spec.length);
  const shown = preload ? unlockQuestion(attempt, attempt.unlock, position) : attempt.questions.find(q => q.position === position);
  checkQuestion(shown, position, spec[position]);
  return attempt;
}

const attemptPath = client => 'test-taking/attempts/' + client.attempt.attemptId;

export async function refreshToken(client) {
  const fresh = client.attempt.preload
    ? await api(attemptPath(client) + '?preload=true&cached=true', { token: client.token })
    : await read(client.token, client.attempt.attemptId);
  assert(fresh.monitoringToken, 'missing refreshed monitoring token');
  client.attempt.monitoringToken = fresh.monitoringToken;
}

export async function show(client, turn, event) {
  const { metrics, position } = turn;
  const { token, attempt } = client;
  if (!attempt.preload) {
    const latest = await metrics.measure('read', () => read(token, attempt.attemptId));
    attempt.monitoringToken = latest.monitoringToken;
    return latest.questions.find(q => q.position === position);
  }
  if (event.unlock) {
    const since = now();
    try {
      const question = unlockQuestion(attempt, event.unlock, position);
      metrics.sample('decrypt', now() - since);
      return question;
    } catch (error) {
      metrics.fail('decrypt', error, client.id);
    }
  }
  if (!event.unlock) {
    const next = await metrics.measure('key', () => api(attemptPath(client) + '?preload=true&cached=true', { token }));
    assert.equal(next.attemptId, attempt.attemptId);
    attempt.monitoringToken = next.monitoringToken;
    if (next.unlock?.position === position) return unlockQuestion(attempt, next.unlock, position);
  }
  const fresh = await metrics.measure('fallback', () => api(attemptPath(client) + '?preload=true', { token }));
  checkEnvelope(fresh, attempt.preload.length);
  assert.equal(fresh.attemptId, attempt.attemptId);
  client.attempt = fresh;
  return unlockQuestion(fresh, fresh.unlock, position);
}

export function recordAnswer(client, questionId, answer, renew = false) {
  const { token, attempt } = client;
  if (!attempt.preload) return save(token, attempt.attemptId, questionId, answer);
  const query = renew ? '?preload=true&renewMonitoring=true' : '?preload=true';
  return api(attemptPath(client) + '/answers/' + questionId + query, { token, method: 'PUT', body: { answer } });
}

// Compute points from the source test independently of the grading response.
// A missing acknowledgement and an incorrectly graded persisted answer are
// different problems. Verify the raw answer, then the score on the actual data.
export function inspect(client, spec, card, row) {
  const { attemptId } = client.attempt;
  const submitted = new Map(card.questions.map(q => [q.questionId, q]));
  let score = 0;
  let valid = card.attemptId === attemptId && card.studentId === client.studentId && row?.selectedAttemptId === attemptId
    && row.submittedAttemptCount === 1 && submitted.size === spec.questions.length && card.questions.length === submitted.size;
  let unexpected = 0;
  for (const original of spec.questions) {
    const q = submitted.get(original.questionId);
    const receipt = client.acknowledged.get(original.questionId);
    const points = Number(q?.studentAnswer === original.expectedAnswer);
    if (receipt) {
      const { totals, answer } = receipt;
      if (q?.studentAnswer === answer) totals.verified++;
      else totals.lost++;
      if (q?.score !== points) totals.wrongPoints++;
    } else if (q?.studentAnswer != null) unexpected++;
    if (q?.score !== points) valid = false;
    score += points;
  }
  for (const grade of [card.grade, row?.grade, row?.attempts?.[0]?.grade]) {
    if (grade?.score !== score || grade?.maxScore !== spec.questions.length) valid = false;
  }
  return { valid, unexpected };
}

// Mirrors PostgreSQL COPY text output for these UUID-valued SingleChoice answers.
export function answerDigest(clients) {
  const hash = createHash('sha256');
  const attempts = new Map(clients.map(client => [client.attempt.attemptId, client.acknowledged]));
  for (const id of [...attempts.keys()].sort()) {
    const answers = attempts.get(id);
    for (const question of [...answers.keys()].sort()) {
      hash.update(id + '\t' + question + '\t' + answers.get(question).answer + '\n');
    }
  }
  return hash.digest('hex');
}
