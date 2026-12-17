import assert from 'node:assert/strict';
import { setTimeout as wait } from 'node:timers/promises';
import { randomUUID } from 'node:crypto';

export const origin = new URL(process.env.PLATFORM_URL ?? 'http://localhost:3000').origin;
const teacherSecretCode = process.env.TEACHER_CODE ?? 'tthack-teacher-local';
const suffix = randomUUID().slice(0, 8);
const accountPassword = 'Mvp-Local-Test-42';

export class HttpError extends Error {
  constructor(status, detail, body) {
    super(detail);
    this.status = status;
    this.body = body;
  }
}

export async function api(path, { token, method = 'GET', body, statuses, key, mime } = {}) {
  const headers = { accept: 'application/json' };
  if (token) headers.authorization = `Bearer ${token}`;
  if (key) headers['idempotency-key'] = key;
  if (method !== 'GET') headers['content-type'] = mime ?? 'application/json';
  const response = await fetch(`${origin}/api/${path}`, {
    method, headers, signal: AbortSignal.timeout(20000), body: mime ? body : JSON.stringify(body)
  });
  const result = await response.text();
  let parsed;
  try { parsed = JSON.parse(result); }
  catch { throw new HttpError(response.status, method + ' ' + path + ' returned non-JSON: ' + result.slice(0, 180)); }
  const label = method + ' ' + path + ' ' + response.status;
  assert.equal(Object.keys(parsed)[0], 'isOk', label);
  const { isOk, ...value } = parsed;
  assert.equal(isOk, response.ok, label);
  if (!isOk) assert.ok(typeof value.errKey === 'string' && value.errKey.length, label);
  if (statuses?.includes(response.status)) return response.status;
  if (!isOk || statuses) throw new HttpError(response.status, label + ' ' + result.slice(0, 450), parsed);
  return Object.keys(value).length === 1 && Array.isArray(value.items) ? value.items : value;
}

export async function until(label, action, timeoutMs = 35000) {
  const deadline = performance.now() + timeoutMs;
  let last;
  while (performance.now() < deadline) {
    try {
      const result = await action();
      if (result) return result;
    } catch (error) {
      if (!(error instanceof HttpError) || ![404, 409, 425, 503].includes(error.status)) throw error;
      last = error.message;
    }
    await wait(180);
  }
  throw new Error(`${label}: timeout${last ? ` (${last})` : ''}`);
}

export const fakeGroup = () => {
  const alphabet = 'АБВГДЕЖЗИКЛМНОПРСТУФХЦЧШЭЮЯ';
  const n = parseInt(randomUUID().slice(0, 8), 16);
  const letters = Array.from({ length: 4 }, (_, index) => alphabet[Math.floor(n / alphabet.length ** index) % alphabet.length]).join('');
  return `${letters}-01-24`;
};

export async function register(role, label, groupId, overrides = {}) {
  const login = `${role.toLowerCase()}_${suffix}_${label}`;
  const route = role === 'Teacher' ? 'register-teacher' : 'register-student';
  const credentials = role === 'Teacher' ? { teacherSecretCode } : { groupId };
  return await api(`identity-service/${route}`, { method: 'POST', body: {
    ...credentials, login, password: accountPassword, firstName: 'Вымышленный', lastName: 'Тестов', middleName: 'Тестович', ...overrides
  } });
}

export function testSpec(navigation, label, {
  manual = false, hidden = false, questions: size = 2, questionSeconds = [], attemptSeconds = 1200
} = {}) {
  const questions = Array.from({ length: size }, (_, i) => {
    const common = { questionId: randomUUID(), content: `Проверочный вопрос ${i + 1}`, maxPoints: 1, explanation: 'Разбор',
      answerOrder: 'Preserve', questionDurationSeconds: questionSeconds[i] ?? null };
    if (i === 1 && manual) {
      return { ...common, kind: 'FreeInput', gradingRule: { mode: 'Manual' } };
    }
    const choices = [{ id: randomUUID(), text: 'Верно' }, { id: randomUUID(), text: 'Неверно' }];
    return { ...common, kind: 'SingleChoice', choices, gradingRule: { mode: 'Exact' }, expectedAnswer: choices[0].id };
  });
  return { name: `Проверка ${label} ${suffix}`, questions, structure: questions.map(question =>
    ({ slotId: randomUUID(), kind: 'Fixed', questionIds: [question.questionId] })), settings: {
    navigation, questionOrder: 'Preserve', allowAnswerEditing: true,
    attemptDurationSeconds: navigation === 'SharedAndControlled' ? null : attemptSeconds,
    resultVisibility: { mode: hidden ? 'Hidden' : 'Visible' }, correctAnswersVisibility: { mode: 'AfterSession' }
  } };
}

export async function publish(token, content) {
  const { draftTestId } = await api('tests-creation/drafts', { token, method: 'POST', body: { name: content.name } });
  const current = await api(`tests-creation/drafts/${draftTestId}`, { token });
  const saved = await api(`tests-creation/drafts/${draftTestId}?revision=${current.revision}`, { token, method: 'PUT', body: content });
  await api(`tests-creation/drafts/${draftTestId}/publish?revision=${saved.revision}`, { token, method: 'POST' });
  const result = await until('published test', async () => {
    const draft = await api(`tests-creation/drafts/${draftTestId}`, { token });
    return draft.publication?.publishedVersion;
  });
  return { draftTestId, testId: result };
}

export async function schedule(token, testId, groupId, name) {
  return await api('sessions/sessions', { token, method: 'POST', body: {
    name, testId, groupIds: [groupId], studentIds: [], maxAttempts: 2,
    start: { mode: 'Manual' }, end: { mode: 'Manual' }
  } });
}

export function command(token, sessionId, verb) {
  return api(`sessions/sessions/${sessionId}/${verb}`, { token, method: 'POST' });
}

export function runtime(token, sessionId) {
  return api(`test-taking/sessions/${sessionId}/runtime`, { token });
}

export function admit(token, code, sessionId) {
  return api('test-taking/admissions', { token, method: 'POST', body: { code, sessionId } });
}

export function control(token, sessionId, verb, body) {
  return api(`test-taking/sessions/${sessionId}/${verb}`, { token, method: body === undefined ? 'POST' : 'PUT', body });
}

export function start(token, sessionId, key = randomUUID()) {
  return api('test-taking/attempts/start', { token, method: 'POST', body: { sessionId }, key });
}

export function read(token, attemptId) {
  return api(`test-taking/attempts/${attemptId}`, { token });
}

export function save(token, attemptId, questionId, answer) {
  return api(`test-taking/attempts/${attemptId}/answers/${questionId}`, { token, method: 'PUT', body: { answer } });
}

export function submit(token, attemptId) {
  return api(`test-taking/attempts/${attemptId}/submit`, { token, method: 'POST' });
}

export function results(token, sessionId) {
  return api(`results/sessions/${sessionId}/results`, { token });
}

export function history(token) {
  return api('results/me/results', { token });
}

export async function openEvents(token, sessionId, signal, preload = false) {
  const response = await fetch(`${origin}/api/test-taking/sessions/${sessionId}/events${preload ? "?preload=true" : ""}`, {
    signal, headers: { authorization: `Bearer ${token}`, accept: 'text/event-stream' }
  });
  if (!response.ok || !response.body) {
    throw new HttpError(response.status, `SSE ${sessionId}: ${response.status}`);
  }
  return response.body.pipeThrough(new TextDecoderStream()).getReader();
}

export async function* events(reader) {
  let buffer = '';
  try {
    for (;;) {
      const { value, done } = await reader.read();
      if (done) return;
      buffer += value;
      const frames = buffer.split(/\r?\n\r?\n/);
      buffer = frames.pop() ?? '';
      for (const frame of frames) {
        const data = frame.split(/\r?\n/).filter(line => line.startsWith('data:')).map(line => line.slice(5).trim()).join('\n');
        if (data) yield JSON.parse(data);
      }
    }
  } finally { reader.releaseLock(); }
}
