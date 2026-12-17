import assert from 'node:assert/strict';
import { createCipheriv, randomBytes } from 'node:crypto';
import test from 'node:test';
import { Metrics, rates, stats } from './controlled-metrics.mjs';
import { answerDigest, inspect, ladder, random, unlockQuestion } from './controlled-questions.mjs';

test('seed 42 reproduces the six baseline intervals, stage 14 accelerates at 2000 participants', () => {
  const rnd = random(42);
  assert.deepEqual(Array.from({ length: 6 }, () => 3000 + Math.floor(rnd() * 2001)),
    [3504, 3176, 4155, 3445, 3751, 3051]);
  assert.deepEqual(ladder.slice(0, 14).map(s => s.sessions * s.size),
    [50, 100, 150, 225, 300, 375, 500, 625, 750, 875, 1050, 1500, 2000, 2000]);
  assert(ladder.every(s => s.minimum === (s.stage < 14 ? 3000 : 2000) && s.sessions <= 40 && s.size <= 300));
});

test('AES-GCM rejects a wrong attempt, position, modified packet or leaked reference', () => {
  const key = randomBytes(32);
  const iv = randomBytes(12);
  const cipher = createCipheriv('aes-256-gcm', key, iv);
  cipher.setAAD(Buffer.from('a:0'));
  const packet = Buffer.concat([iv, cipher.update('{"content":"Вопрос"}'), cipher.final(), cipher.getAuthTag()]);
  const attempt = { attemptId: 'a', preload: [packet.toString('base64')] };
  const unlock = { attemptId: 'a', position: 0, key: key.toString('base64') };
  assert.equal(unlockQuestion(attempt, unlock, 0).content, 'Вопрос');
  assert.throws(() => unlockQuestion(attempt, { ...unlock, expectedAnswer: 'secret' }, 0));
  assert.throws(() => unlockQuestion(attempt, unlock, 1));
  assert.throws(() => unlockQuestion({ ...attempt, attemptId: 'b' }, { ...unlock, attemptId: 'b' }, 0));
  packet[14] ^= 1;
  assert.throws(() => unlockQuestion({ ...attempt, preload: [packet.toString('base64')] }, unlock, 0));
});

test('grading independently detects lost acknowledgements and incorrect points', () => {
  const totals = new Metrics().verification;
  const client = { attempt: { attemptId: 'a' }, studentId: 's',
    acknowledged: new Map([['q', { answer: 'yes', totals }]]) };
  const spec = { questions: [{ questionId: 'q', expectedAnswer: 'yes' }] };
  const grade = { score: 1, maxScore: 1 };
  const card = { attemptId: 'a', studentId: 's', questions: [{ questionId: 'q', studentAnswer: 'yes', score: 1 }], grade };
  const row = { selectedAttemptId: 'a', submittedAttemptCount: 1, grade, attempts: [{ grade }] };
  assert(inspect(client, spec, card, row).valid);
  assert.equal(totals.verified, 1);
  card.questions[0].studentAnswer = 'no';
  assert(!inspect(client, spec, card, row).valid);
  assert.equal(totals.lost, 1);
  assert.equal(totals.wrongPoints, 1);
});

test('answer digest matches ordered PostgreSQL COPY text rows', () => {
  const clients = [['b', [['q3', 'z']]], ['a', [['q2', 'y'], ['q1', 'x']]]].map(([attemptId, rows]) => ({
    attempt: { attemptId }, acknowledged: new Map(rows.map(([id, answer]) => [id, { answer }]))
  }));
  assert.equal(answerDigest(clients), '08b8fa23d3668582375c2300a3b77b2d185fb9f8eefd9616f69a97baed508ca6');
});

test('nearest rank p99, long tail and full-second throughput exclude partial windows from peak', () => {
  const samples = stats([...Array.from({ length: 99 }, (_, n) => n + 1), 3000]);
  assert.equal(samples.p99Ms, 99);
  assert.equal(samples.over1s, 1);
  const speed = rates([...Array(10).fill(10), 20, 100], 11.5);
  assert.equal(speed.maxRps, 20);
  assert.equal(speed.min10sRps, 10);
  assert.equal(speed.max10sRps, 11);
  assert.equal(speed.avgRps, 19.13);
});
