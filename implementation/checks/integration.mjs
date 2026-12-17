import { unlockQuestion } from "./controlled-questions.mjs";
import { blocks, upload, verifyDownload } from "./content.mjs";
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { setTimeout as wait } from 'node:timers/promises';
import { admit, api, command, control, events, fakeGroup, history, openEvents, publish, read, register, results,
  runtime, save, schedule, start, submit, testSpec, until } from './platform-api.mjs';

const group = fakeGroup();
const checkLogin = login => api('identity-service/check-login', { method: 'POST', body: { login } });
const freeLogin = randomUUID();
assert.deepEqual(await checkLogin(freeLogin), { available: true });
const [teacher, otherTeacher, learner, absent, outsider] = await Promise.all([
  register('Teacher', 'main'), register('Teacher', 'other'),
  register('Student', 'learner', group), register('Student', 'absent', group, { login: freeLogin }),
  register('Student', 'outsider', group.replace('-01-24', '-02-24'))
]);

function fieldErrors(status, fields) {
  return error => {
    assert.equal(error.status, status);
    assert.deepEqual(Object.keys(error.body?.fields ?? {}).sort(), [...fields].sort());
    for (const field of fields) {
      assert.ok(Array.isArray(error.body.fields[field]));
      assert.ok(error.body.fields[field].some(message => typeof message === 'string' && message.trim()));
    }
    return true;
  };
}

await assert.rejects(checkLogin('   '), fieldErrors(422, ['login']));
await assert.rejects(checkLogin(' ' + freeLogin.toUpperCase() + ' '), fieldErrors(409, ['login']));
await assert.rejects(register('Student', 'learner', group), fieldErrors(409, ['login']));
await assert.rejects(register('Teacher', 'wrong-secret', undefined, { teacherSecretCode: randomUUID() }),
  fieldErrors(403, ['teacherSecretCode']));
await assert.rejects(register('Student', 'invalid-fields', 'invalid', {
  login: '', password: 'tiny', firstName: '123', lastName: '456', middleName: '789'
}), fieldErrors(422, ['login', 'password', 'firstName', 'lastName', 'middleName', 'groupId']));
await assert.rejects(api('identity-service/login', {
  method: 'POST', body: { login: randomUUID(), password: randomUUID() }
}), fieldErrors(401, []));
console.log('Регистрация: занятый логин, неверный код преподавателя и валидация размечены по полям.');

async function nextEvent(stream, subscription, matches) {
  const timer = setTimeout(() => subscription.abort(new Error('SSE update timeout')), 10000);
  try {
    for (;;) {
      const { done, value } = await stream.next();
      if (done) throw new Error('SSE ended before the expected event');
      if (matches(value)) return value;
    }
  } finally { clearTimeout(timer); }
}

await api('tests-creation/drafts', { token: teacher.token, method: 'POST', body: { name: '   ' }, statuses: [422] });
const { draftTestId: emptyId } = await api('tests-creation/drafts', { token: teacher.token, method: 'POST', body: { name: 'Проверка редакций' } });
const draftPath = `tests-creation/drafts/${emptyId}`;
const empty = await api(draftPath, { token: teacher.token });
assert.equal(empty.content.name, 'Проверка редакций');
assert.equal(empty.content.cover.preset, 'hills');
const emptyCard = (await api('tests-creation/drafts', { token: teacher.token })).find(draft => draft.draftTestId === emptyId);
assert.equal(emptyCard.cover.preset, 'hills');
assert.equal(emptyCard.bankQuestionCount, 0);
assert.equal(emptyCard.variantQuestionCount, 0);
assert.equal(emptyCard.navigation, 'FreeNavigation');
assert.equal(emptyCard.attemptDurationSeconds, 1200);
assert.ok(Date.parse(emptyCard.createdAt) <= Date.parse(emptyCard.updatedAt));
assert.ok(!('content' in emptyCard) && !('questions' in emptyCard));
await api(`${draftPath}/publish?revision=${empty.revision}`, { token: teacher.token, method: 'POST', statuses: [422] });
const draftBody = { ...empty.content, name: 'Проверка редакций после правки' };
const savedDraft = await api(`${draftPath}?revision=${empty.revision}`, { token: teacher.token, method: 'PUT', body: draftBody });
assert.equal(savedDraft.revision, empty.revision + 1);
const repeatedSave = await api(`${draftPath}?revision=${empty.revision}`, { token: teacher.token, method: 'PUT', body: draftBody });
assert.equal(repeatedSave.revision, savedDraft.revision);
await api(`${draftPath}?revision=${empty.revision}`, { token: teacher.token, method: 'PUT',
  body: { ...draftBody, name: 'Устаревшая редакция' }, statuses: [409] });
await api(`${draftPath}/publish?revision=${empty.revision}`, { token: teacher.token, method: 'POST', statuses: [409] });
await api(`tests-creation/drafts/${emptyId}`, { token: otherTeacher.token, statuses: [403, 404] });

const controlledTest = testSpec('SharedAndControlled', 'управляемая', { manual: true, questionSeconds: [null, 8] });
const items = await blocks(teacher.token);
controlledTest.questions[0].contentItems = items;
const key = items.at(-1).data.file.objectKey;
const resource = 'tests-creation/attachments/' + key;
await verifyDownload(resource, teacher.token);
await api(resource, { statuses: [401] });
await api(resource, { token: otherTeacher.token, statuses: [403, 404] });
await upload(teacher.token, 'image', 'photo.txt', 'application/octet-stream', Buffer.from('text'), [422]);
await upload(teacher.token, 'file', 'large.dat', 'application/octet-stream', Buffer.alloc(16 * 1024 * 1024 + 1), [413]);
const invalid = structuredClone(controlledTest);
invalid.questions[0].contentItems[0].data.html = '<p style="display:none">Скрытый текст</p>';
await api(draftPath + '?revision=' + savedDraft.revision, { token: teacher.token, method: 'PUT', body: invalid, statuses: [422] });
await api(draftPath, { token: otherTeacher.token, method: 'DELETE', statuses: [403, 404] });
assert.ok((await api('tests-creation/drafts', { token: teacher.token })).some(item => item.name === draftBody.name));
const latest = testSpec('FreeNavigation', 'Обновлённая структура');
latest.settings.questionOrder = 'Random';
const edited = await api(draftPath + '?revision=' + savedDraft.revision, { token: teacher.token, method: 'PUT', body: latest });
const main = { name: 'Настройки вкладки', cover: empty.content.cover, settings: { ...empty.content.settings, attemptDurationSeconds: null } };
const putMain = (body, token = teacher.token, statuses) => api(draftPath + '/main', { method: 'PUT', token, body, statuses });
await putMain(main, otherTeacher.token, [403, 404]);
await putMain({ ...main, name: ' ' }, teacher.token, [422]);
const updatedMain = await putMain(main);
assert.equal(updatedMain.revision, edited.revision + 1);
assert.deepEqual(updatedMain.content.questions, edited.content.questions);
assert.deepEqual(updatedMain.content.structure, edited.content.structure);
assert.equal(updatedMain.content.settings.questionOrder, 'Random');
assert.equal(updatedMain.content.settings.attemptDurationSeconds, null);
assert.equal((await putMain(main)).revision, updatedMain.revision);
assert.equal((await putMain({ ...main, name: 'Последняя правка' })).content.name, 'Последняя правка');
await api(draftPath, { token: teacher.token, method: 'DELETE' });
assert.ok(!(await api('tests-creation/drafts', { token: teacher.token })).some(item => item.draftTestId === emptyId));
await api(draftPath, { token: teacher.token, statuses: [404] });
const { testId: controlledVersion, draftTestId } = await publish(teacher.token, controlledTest);
const reloaded = await api('tests-creation/drafts/' + draftTestId, { token: teacher.token });
assert.deepEqual(reloaded.content.questions[0].contentItems, items);
const bank = await api('tests-storage/question-bank', { token: teacher.token });
assert.deepEqual(bank.find(q => q.testId === controlledVersion && q.question.questionId === controlledTest.questions[0].questionId).question.contentItems, items);
const changed = structuredClone(reloaded.content);
changed.questions[0].contentItems.reverse();
await api('tests-creation/drafts/' + draftTestId + '?revision=' + reloaded.revision, { token: teacher.token, method: 'PUT', body: changed });
assert.deepEqual((await api('tests-storage/tests/' + controlledVersion, { token: teacher.token })).content.questions[0].contentItems, items);
await api(`tests-storage/tests/${controlledVersion}`, { token: learner.token, statuses: [403, 404] });
await api(`tests-storage/internal/tests/${controlledVersion}/variants`, { token: teacher.token, method: 'POST',
  body: { batchId: randomUUID(), count: 1 }, statuses: [403, 404] });
await api(`tests-storage/tests/${controlledVersion}/archived`, { token: otherTeacher.token, method: 'PUT',
  body: { archived: true }, statuses: [403, 404] });
const { sessionId } = await schedule(teacher.token, controlledVersion, group, 'Проверка управляемой сессии');
const versionPath = 'tests-storage/tests/' + controlledVersion;
const setArchived = (archived, statuses) => api(versionPath + '/archived', {
  token: teacher.token, method: 'PUT', body: { archived }, statuses
});
await setArchived(true, [409]);
await api(versionPath, { token: teacher.token, method: 'DELETE', statuses: [404] });
const activityPath = 'test-taking/session-activity?testId=' + controlledVersion;
await until('planned activity', async () => (await api(activityPath, { token: teacher.token }))
  .some(row => row.sessionId === sessionId && row.status === 'Scheduled' && row.attempts === 0));
assert.deepEqual(await api(activityPath, { token: otherTeacher.token }), []);
await api(`sessions/sessions/${sessionId}/start`, { token: otherTeacher.token, method: 'POST', statuses: [403, 404] });
await command(teacher.token, sessionId, 'start');
await until('all assigned participants prepared', async () => {
  const view = await runtime(teacher.token, sessionId);
  return view.participants?.length === 2 && ['Ready', 'Running'].includes(view.status);
});
await setArchived(true, [409]);
const previousRun = (await control(teacher.token, sessionId, 'runs')).run;
assert.match(previousRun.joinCode, /^\d{6}$/);
await control(teacher.token, sessionId, `runs/${previousRun.runId}/finish`);
const waiting = await control(teacher.token, sessionId, 'runs');
const { joinCode } = waiting.run;
assert.match(joinCode, /^\d{6}$/);
assert.notEqual(joinCode, previousRun.joinCode);
assert.equal(waiting.run.currentPosition, -1);
assert.equal(waiting.run.question ?? null, null);
assert.equal(waiting.connectedStudentCount, 0);
await assert.rejects(admit(learner.token, previousRun.joinCode, sessionId), { status: 422 });
await assert.rejects(admit(learner.token, joinCode, randomUUID()), { status: 422 });
for (let retry = 0; retry < 5; retry++) {
  await assert.rejects(admit(outsider.token, joinCode, sessionId), { status: 422 });
}
await assert.rejects(admit(outsider.token, joinCode, sessionId), { status: 429 });

const anonymousView = await runtime(learner.token, sessionId);
assert.equal(anonymousView.admitted, false);
assert.equal(anonymousView.canStart, false);
assert.equal(anonymousView.run.question ?? null, null);
assert.equal(anonymousView.run.joinCode ?? null, null);
await assert.rejects(start(learner.token, sessionId), { status: 403 });
assert.deepEqual(await admit(learner.token, joinCode, sessionId), { sessionId }, 'QR admission');
assert.deepEqual(await admit(learner.token, joinCode), { sessionId }, 'six-digit code can repeat the admission');
await assert.rejects(start(learner.token, sessionId), { status: 409 });

const subscription = new AbortController();
let secondTab = new AbortController();
const teacherSubscription = new AbortController();
try {
  const teacherStream = events(await openEvents(teacher.token, sessionId, teacherSubscription.signal));
  await nextEvent(teacherStream, teacherSubscription, () => true);
  const sse = events(await openEvents(learner.token, sessionId, subscription.signal, true));
  const sseSecondTab = events(await openEvents(learner.token, sessionId, secondTab.signal));
  await Promise.all([nextEvent(sse, subscription, () => true), nextEvent(sseSecondTab, secondTab, () => true)]);
  await nextEvent(teacherStream, teacherSubscription, event => event.presence === true);
  await until('teacher observes one connected learner across two tabs', async () => {
    const view = await runtime(teacher.token, sessionId);
    return view.connectedStudentCount === 1
      && view.participants.some(row => row.studentId === learner.user.userId && row.connected)
      && view.participants.some(row => row.studentId === absent.user.userId && !row.connected);
  });
  const admittedView = await runtime(learner.token, sessionId);
  assert.equal(admittedView.admitted, true);
  assert.equal(admittedView.canStart, false);
  assert.equal(admittedView.connectedStudentCount, 1);
  assert.equal(admittedView.run.question ?? null, null);
  assert.equal(admittedView.run.joinCode ?? null, null);

  const firstQuestionOpened = await control(teacher.token, sessionId, 'current-question', { position: 0 });
  assert.equal(firstQuestionOpened.run.question.expectedAnswer ?? null, null);
  assert.equal(firstQuestionOpened.run.question.explanation ?? null, null);
  assert.equal(firstQuestionOpened.completedStudentCount, 0);
  assert.equal(firstQuestionOpened.answeredStudentCount, 0);
  await Promise.all([
    nextEvent(sse, subscription, event => event.stateVersion >= firstQuestionOpened.stateVersion),
    nextEvent(sseSecondTab, secondTab, event => event.stateVersion >= firstQuestionOpened.stateVersion)
  ]);
  secondTab.abort();
  assert.ok((await runtime(learner.token, sessionId)).canStart);
  const unadmitted = await runtime(absent.token, sessionId);
  assert.equal(unadmitted.admitted, false);
  assert.equal(unadmitted.run.question ?? null, null);
  assert.equal(unadmitted.run.questionDeadline ?? null, null);
  await assert.rejects(start(absent.token, sessionId), { status: 403 });

  const [first, repeated] = await Promise.all([
    start(learner.token, sessionId),
    api('test-taking/attempts/start?preload=true', { token: learner.token, method: 'POST', body: { sessionId } })
  ]);
  assert.equal(repeated.preload.length, 2);
  assert.deepEqual(repeated.questions, []);
  assert.deepEqual(unlockQuestion(repeated, repeated.unlock, 0), first.questions[0]);
  assert.throws(() => unlockQuestion(repeated, { ...repeated.unlock, position: 1 }, 1));
  assert.equal((await api(`test-taking/sessions/${sessionId}/runtime?preload=true`, { token: learner.token })).run.question, null);
  assert.ok(Number.isFinite(Date.parse(first.serverTime)));
  assert.equal(first.attemptId, repeated.attemptId, 'one active attempt across tabs');
  assert.equal(first.deadline ?? null, null, 'managed run has no overall attempt deadline');
  const attemptId = first.attemptId;
  await api(`test-taking/attempts/${attemptId}`, { token: absent.token, statuses: [403, 404] });
  const firstQuestion = controlledTest.questions[0];
  const shown = first.questions.find(question => question.questionId === firstQuestion.questionId);
  assert.ok(shown);
  assert.deepEqual(shown.contentItems, items);
  const studentFile = 'test-taking/attempts/' + attemptId + '/attachments/' + key;
  await verifyDownload(studentFile, learner.token);
  await api(studentFile, { token: absent.token, statuses: [403, 404] });
  assert.equal(shown.expectedAnswer ?? null, null);
  assert.equal(shown.explanation ?? null, null);
  assert.ok(!JSON.stringify(first).includes('gradingRule'), 'wire DTO hides grading rules');
  await save(learner.token, attemptId, firstQuestion.questionId, firstQuestion.expectedAnswer);
  assert.equal((await runtime(teacher.token, sessionId)).answeredStudentCount, 1);
  assert.equal((await runtime(learner.token, sessionId)).answeredStudentCount ?? null, null);
  assert.equal((await read(learner.token, attemptId)).questions.find(question =>
    question.questionId === firstQuestion.questionId).answer, firstQuestion.expectedAnswer);

  const signal = { eventId: randomUUID(), pageInstanceId: randomUUID(), sequence: 1,
    occurredAt: first.startedAt, questionId: firstQuestion.questionId, signal: { type: 'page_reloaded', navigationType: 'reload' } };
  const entry = `monitoring/attempts/${attemptId}/monitoring-events`;
  for (let count = 0; count < 2; count++) {
    const ack = await api(entry, { method: 'POST', token: first.monitoringToken, body: { events: [signal] } });
    assert.deepEqual(ack.acknowledgedEventIds, [signal.eventId]);
  }
  await api(entry, { token: otherTeacher.token, statuses: [403, 404] });

  await api('monitoring/sessions/' + sessionId + '/monitoring-events', { token: otherTeacher.token, statuses: [403, 404] });
  const paste = { ...signal, sequence: 2, eventId: randomUUID(), signal: { type: 'text_pasted', text: 'тест', characterCount: 4, region: 'test' } };
  const presence = 'monitoring/attempts/' + attemptId + '/presence';
  for (const focused of [true, false]) {
    await api(presence, { token: first.monitoringToken, method: 'POST', body: {
      pageInstanceId: signal.pageInstanceId, sequence: focused ? 1 : 2, visible: true, focused
    } });
    await api(entry, { method: 'POST', token: first.monitoringToken, body: { events: [paste] } });
  }
  await api(entry, { method: 'POST', token: first.monitoringToken, body: { events: [{...paste, eventId:randomUUID(), sequence:3,
    signal: { type:'text_pasted', region:'test', text:'x'.repeat(530000), characterCount:530000 } }] }, statuses:[413] });
  const revealed = await control(teacher.token, sessionId, 'reveal-current-answer');
  assert.equal(revealed.run.question.expectedAnswer, firstQuestion.expectedAnswer);
  assert.equal(revealed.run.acceptingAnswers, false);
  assert.equal((await read(learner.token, attemptId)).questions[0].explanation, firstQuestion.explanation);
  const revealEvent = await nextEvent(sse, subscription, event => event.stateVersion >= revealed.stateVersion);
  assert.equal(revealEvent.unlock.expectedAnswer, firstQuestion.expectedAnswer);
  assert.equal(revealEvent.unlock.answer, firstQuestion.expectedAnswer);
  assert.equal(revealEvent.unlock.explanation, firstQuestion.explanation);
  const timedQuestion = controlledTest.questions[1];
  const secondQuestionOpened = await control(teacher.token, sessionId, 'current-question', { position: 1 });
  assert.equal(secondQuestionOpened.answeredStudentCount, 0);
  const nextView = await read(learner.token, attemptId);
  assert.deepEqual(nextView.answeredPositions, [0]);
  assert.equal(nextView.questions.length, 1);
  assert.equal(nextView.questions[0].position, 1);
  const originalDeadline = Date.parse(secondQuestionOpened.run.questionDeadline);
  assert.ok(Number.isFinite(originalDeadline));
  const invisibleTimer = (await runtime(absent.token, sessionId)).run;
  assert.equal(invisibleTimer.questionDeadline ?? null, null);
  assert.equal(invisibleTimer.question ?? null, null);
  const transition = await nextEvent(sse, subscription, event => event.stateVersion >= secondQuestionOpened.stateVersion);
  assert.equal(transition.run.question, null);
  assert.deepEqual(unlockQuestion(repeated, transition.unlock, 1), nextView.questions[0]);
  const refreshed = await api(`test-taking/attempts/${attemptId}?preload=true&cached=true`, { token: learner.token });
  assert.equal(refreshed.preload, undefined);
  assert.equal(refreshed.unlock.key, transition.unlock.key);
  assert.ok(refreshed.monitoringToken);
  const paused = (await control(teacher.token, sessionId, 'pause')).run;
  assert.equal(paused.paused, true);
  assert.equal(paused.questionDeadline ?? null, null);
  assert.ok(paused.questionRemainingSeconds > 0);
  await assert.rejects(save(learner.token, attemptId, timedQuestion.questionId, 'Ответ на паузе'), { status: 409 });
  await wait(1200);
  secondTab = new AbortController();
  const reconnected = events(await openEvents(learner.token, sessionId, secondTab.signal));
  await nextEvent(reconnected, secondTab, () => true);
  const afterReconnect = await runtime(learner.token, sessionId);
  assert.equal(afterReconnect.admitted, true);
  assert.equal(afterReconnect.connectedStudentCount, 1);
  assert.equal(afterReconnect.run.paused, true);
  assert.equal(afterReconnect.run.questionRemainingSeconds, paused.questionRemainingSeconds);
  const resumed = (await control(teacher.token, sessionId, 'resume')).run;
  assert.equal(resumed.paused, false);
  assert.ok(Date.parse(resumed.questionDeadline) > originalDeadline);
  await save(learner.token, attemptId, timedQuestion.questionId, 'Ответ для ручной проверки');
  await until('question deadline closes answers', async () => !(await runtime(learner.token, sessionId)).run.acceptingAnswers, 15000);
  await assert.rejects(save(learner.token, attemptId, timedQuestion.questionId, 'Ответ после дедлайна'), { status: 409 });
  await command(teacher.token, sessionId, 'finish');
  await command(teacher.token, sessionId, 'finish');

  await until('all submissions and absentee finalized', async () => {
    const sheet = await results(teacher.token, sessionId);
    return sheet.finalized && sheet.participants.some(p => p.status === 'Pending')
      && sheet.participants.some(p => p.studentId === absent.user.userId && p.status === 'NotTaken');
  });
  await api(`test-taking/attempts/${attemptId}/answers/${firstQuestion.questionId}`, {
    token: learner.token, method: 'PUT', body: { answer: firstQuestion.choices[1].id }, statuses: [409, 422, 423]
  });
  assert.equal((await runtime(teacher.token, sessionId)).completedStudentCount, 1);
  const pending = (await history(learner.token)).find(row => row.sessionId === sessionId);
  assert.deepEqual(pending.attempts[0].questionScores, { [timedQuestion.questionId]: null });
  const grading = await until('manual grading card', () => api(`grading/attempts/${attemptId}/grading`, { token: teacher.token }));
  assert.deepEqual(grading.questions[0].contentItems, items);
  const grade = await api(`grading/attempts/${attemptId}/grades`, { token: teacher.token, method: 'PUT', body: {
    revision: grading.revision, questionGrades: [{ questionId: controlledTest.questions[1].questionId, score: 0.5 }]
  } });
  assert.equal(grade.grade.score, 1.5);
  assert.equal(grade.revision, grading.revision + 1);
  const staleChange = { questionGrades: [{ questionId: controlledTest.questions[1].questionId, score: 0 }] };
  await api(`grading/attempts/${attemptId}/grades`, { token: teacher.token, method: 'PUT',
    body: staleChange, statuses: [422] });
  await api(`grading/attempts/${attemptId}/grades`, { token: teacher.token, method: 'PUT',
    body: { ...staleChange, revision: grading.revision }, statuses: [409] });
  const persistedGrade = await api(`grading/attempts/${attemptId}/grading`, { token: teacher.token });
  assert.equal(persistedGrade.grade.score, 1.5);
  assert.equal(persistedGrade.revision, grade.revision);
  const graded = await until('student grade visible', async () => (await history(learner.token)).find(
    row => row.sessionId === sessionId && row.grade?.score === 1.5));
  assert.deepEqual(graded.attempts[0].questionScores, { [firstQuestion.questionId]: 1, [timedQuestion.questionId]: 0.5 });
  const log = await until('journal gathered', async () => {
    const data = await api(entry, { token: teacher.token });
    return data.state === 'Gathered' ? data : null;
  });
  assert.equal(log.events.filter(event => event.eventId === signal.eventId).length, 1);
  assert.deepEqual(log.events.filter(e => e.eventId === paste.eventId).map(e => e.signal), [paste.signal]);
  assert.ok(log.intervals.length > 0);
  assert.deepEqual((await read(learner.token, attemptId)).questions[0].contentItems, items);
  await verifyDownload(studentFile, learner.token);
  console.log('Семь блоков, неизменность публикации, приватность вложений, присутствие и повторная доставка проверены.');
  console.log('Управляемый режим: QR и код, нулевой вопрос, уникальное присутствие, SSE, таймер, автосдача, ручная проверка и журнал.');
} finally {
  subscription.abort();
  secondTab.abort();
  teacherSubscription.abort();
}

await until('archive after closure', async () => (await setArchived(true)).archived);
assert.ok(!(await api('tests-storage/tests', { token: teacher.token })).some(version => version.testId === controlledVersion));
const archivedTests = () => api('tests-storage/tests?archived=true', { token: teacher.token });
const archivedVersion = (await archivedTests()).find(version => version.testId === controlledVersion);
assert.ok(Date.parse(archivedVersion.archivedAt));
assert.equal(archivedVersion.bankQuestionCount, controlledTest.questions.length);
assert.equal(archivedVersion.variantQuestionCount, controlledTest.structure.length);
const activity = (await api(activityPath, {token:teacher.token})).find(row => row.sessionId === sessionId);
assert.equal(activity.status, 'Finished');
assert.ok(activity.attempts > 0);
await api(versionPath, { token: otherTeacher.token, method:'DELETE', statuses:[404] });
await setArchived(false);
const anotherSession = await schedule(otherTeacher.token, controlledVersion, group, 'Проверка сессии другого преподавателя');
await setArchived(true, [409]);
await command(otherTeacher.token, anotherSession.sessionId, 'cancel');
await setArchived(true);
await api(versionPath, {token:teacher.token, method:'DELETE'});
await api(versionPath, {token:teacher.token, statuses:[404]});
await setArchived(false, [404]);
assert.ok(!(await archivedTests()).some(version => version.testId === controlledVersion));
assert.ok((await results(teacher.token,sessionId)).finalized);

const independentTest = testSpec('FreeNavigation', 'самостоятельная', { hidden: true, questions: 1 });
const { testId: independentVersion } = await publish(teacher.token, independentTest);
const independent = (await schedule(teacher.token, independentVersion, group, 'Проверка самостоятельной сессии')).sessionId;
await command(teacher.token, independent, 'start');
await until('independent ready', async () => (await runtime(learner.token, independent)).canStart);

const firstIndependent = await start(learner.token, independent);
const q = independentTest.questions[0];
await save(learner.token, firstIndependent.attemptId, q.questionId, q.choices[1].id);
await submit(learner.token, firstIndependent.attemptId);
await submit(learner.token, firstIndependent.attemptId);
const secondIndependent = await start(learner.token, independent);
assert.notEqual(firstIndependent.attemptId, secondIndependent.attemptId);
await save(learner.token, secondIndependent.attemptId, q.questionId, q.expectedAnswer);
await submit(learner.token, secondIndependent.attemptId);
await until('automatic highest graded attempt', async () => (await results(teacher.token, independent))
  .participants.some(p => p.studentId === learner.user.userId && p.selectedAttemptId === secondIndependent.attemptId));
const override = await api(`results/sessions/${independent}/results/${learner.user.userId}/selected-attempt`, {
  token: teacher.token, method: 'PUT', body: { attemptId: firstIndependent.attemptId }
});
assert.equal(override.selectedAttemptId, firstIndependent.attemptId);
assert.equal(override.grade.score, 0);
const hidden = await until('student hidden history', async () => (await history(learner.token)).find(
  row => row.sessionId === independent && row.attempts.length === 2));
assert.equal(hidden.resultsVisible, false);
assert.equal(hidden.grade ?? null, null);
assert.ok(hidden.attempts.every(item => item.grade == null && item.questionScores == null));
console.log('Самостоятельный режим: две попытки, идемпотентная сдача, лучший результат, ручной выбор, скрытые баллы.');

const shortTest = testSpec('FreeNavigation', 'дедлайн самостоятельной попытки', { questions: 1, attemptSeconds: 2 });
const { testId: shortVersion } = await publish(teacher.token, shortTest);
const shortSession = (await schedule(teacher.token, shortVersion, group, 'Проверка дедлайна попытки')).sessionId;
await command(teacher.token, shortSession, 'start');
await until('short solo session ready', async () => (await runtime(learner.token, shortSession)).canStart);
const shortAttempt = await start(learner.token, shortSession);
assert.equal(Date.parse(shortAttempt.deadline) - Date.parse(shortAttempt.startedAt), 2000);
await until('solo attempt timeout', async () => (await read(learner.token, shortAttempt.attemptId)).finishedAt, 15000);
await assert.rejects(save(learner.token, shortAttempt.attemptId, shortTest.questions[0].questionId,
  shortTest.questions[0].expectedAnswer), { status: 409 });
await command(teacher.token, shortSession, 'finish');
console.log('Дедлайн самостоятельной попытки сохраняется и закрывает приём ответов.');

const scheduledStart = new Date(Date.now() + 5000).toISOString();
const scheduledEnd = new Date(Date.now() + 16000).toISOString();
const { sessionId: timed } = await api('sessions/sessions', { token: teacher.token, method: 'POST', body: {
  name: 'Проверка расписания', testId: independentVersion, groupIds: [], studentIds: [learner.user.userId],
  maxAttempts: 1, start: { mode: 'Scheduled', at: scheduledStart }, end: { mode: 'Scheduled', at: scheduledEnd }
} });
await until('scheduled admission', async () => (await runtime(learner.token, timed)).canStart);
const timedAttempt = await start(learner.token, timed);
await until('schedule closed with outstanding submission', async () => {
  const sheet = await results(teacher.token, timed);
  return sheet.finalized && sheet.participants.some(person =>
    person.attempts.some(row => row.attemptId === timedAttempt.attemptId && row.finishedAt));
});
const { sessionId: cancelled } = await schedule(teacher.token, independentVersion, group, 'Проверка отмены');
await command(teacher.token, cancelled, 'cancel');
await command(teacher.token, cancelled, 'cancel');
assert.equal((await api(`sessions/sessions/${cancelled}`, { token: learner.token })).status, 'Cancelled');
console.log('Расписание: подготовка и завершение по времени, повторная отмена.');

const forwardTest = testSpec('OnlyForward', 'самостоятельная с проверкой', { manual: true, attemptSeconds: null });
forwardTest.questions[1].maxPoints = 4;
Object.assign(forwardTest.structure[1], { kind: 'Random', questionDurationSeconds: 30 });
const forwardVersion = await publish(teacher.token, forwardTest);
const forwardId = (await schedule(teacher.token, forwardVersion.testId, group, 'Проверка навигации')).sessionId;
await command(teacher.token, forwardId, 'start');
const available = await until('forward ready', async () => {
  const view = await runtime(learner.token,forwardId);
  return view.canStart && view;
});
assert.equal(available.attemptDurationSeconds, forwardTest.settings.attemptDurationSeconds);
const forward = await start(learner.token,forwardId);
assert.equal(forward.deadline, null);
const id = forward.attemptId;
assert.equal(forward.questions.length, 1);
const [auto, manual] = forwardTest.questions;
await save(learner.token,id,auto.questionId,auto.expectedAnswer);
const position = 'test-taking/attempts/'+id+'/position';
const encrypted = await api(`test-taking/attempts/${id}?preload=true`, { token: learner.token });
assert.equal(encrypted.unlock.answer, auto.expectedAnswer);
assert.equal(encrypted.unlock.expectedAnswer, undefined);
assert.equal(unlockQuestion(encrypted, encrypted.unlock, 0).answer, null);
const moved = await api(position + '?preload=true',{token:learner.token,method:'PUT',body:{position:1}});
assert.equal(moved.preload, undefined);
assert.equal(moved.questions.length, 0);
assert.equal(unlockQuestion(encrypted, moved.unlock, 1).questionId, manual.questionId);
await api(position,{token:learner.token,method:'PUT',body:{position:0},statuses:[409]});
const savedForward = await api(`test-taking/attempts/${id}/answers/${manual.questionId}?preload=true&renewMonitoring=true`,
  { token: learner.token, method: 'PUT', body: { answer: 'Ответ для ручной проверки' } });
assert.equal(savedForward.answeredCount, 2);
assert.equal(savedForward.questions, undefined);
assert.ok(savedForward.monitoringToken);
const active = await read(learner.token,id);
assert.equal(active.answeredCount,2);
assert.equal(active.currentPosition,1);
assert.equal(active.questions[0].maxScore, 4);
assert.ok(Date.parse(active.questionDeadline) > Date.parse(active.serverTime));
assert.equal((await read(learner.token,id)).questionDeadline, active.questionDeadline);
const buffered = {eventId:randomUUID(),pageInstanceId:randomUUID(),sequence:1,questionId:manual.questionId,
  occurredAt:active.serverTime,signal:{type:'page_hidden',visibilityState:'hidden'}};
await submit(learner.token,id);
await submit(learner.token,id);
const finished = await read(learner.token,id);
assert.ok(finished.finishedAt && finished.monitoringToken);
const afterSubmission = await api(`test-taking/attempts/${id}?preload=true`, { token: learner.token });
assert.ok(!afterSubmission.unlock && !afterSubmission.preload);
const timelinePath = `test-taking/sessions/${forwardId}/timeline?attemptId=${id}`;
await api(timelinePath, { token: learner.token, statuses: [403] });
await api(timelinePath, { token: otherTeacher.token, statuses: [404] });
const actions = await api(timelinePath, { token: teacher.token });
assert.deepEqual(actions.map(action => action.kind), ['Started', 'Answered', 'Navigated', 'Answered', 'Submitted']);
const endLog = 'monitoring/attempts/'+id+'/monitoring-events';
const opts = {method:'POST',token:finished.monitoringToken};
await api(endLog,{...opts,body:{events:[buffered]}});
await api(endLog,{...opts,body:{events:[{...buffered,eventId:randomUUID(),sequence:2,occurredAt:new Date(Date.parse(finished.finishedAt)+1).toISOString()}]},statuses:[409]});
await api('monitoring/attempts/'+id+'/presence',{...opts,body:{pageInstanceId:buffered.pageInstanceId,sequence:2,visible:true,focused:true},statuses:[409]});
const forwardCard = await until('forward grading',()=>api('grading/attempts/'+id+'/grading',{token:teacher.token}));
await api('grading/attempts/'+id+'/grades',{token:teacher.token,method:'PUT',body:{revision:forwardCard.revision,questionGrades:[{questionId:manual.questionId,score:1}]}});
await until('forward grade in history',async()=>(await history(learner.token)).some(row=>row.sessionId===forwardId&&row.grade?.score===2));
console.log('Только вперёд, ручная проверка, запоздалая доставка, запрет наблюдения после сдачи и история проверены.');

const protectedTest = testSpec('SharedAndControlled', 'настройки назначения', { questions: 1 });
const { testId: protectedVersion } = await publish(teacher.token, protectedTest);
const assignment = {
  testId: protectedVersion, name: 'Проверка состава и настроек', groupIds: [group],
  studentIds: [learner.user.userId], start: { mode: 'Manual' }, end: { mode: 'Manual' },
  maxAttempts: 2, monitoringEnabled: false, obfuscationEnabled: true
};
const create = body => api('sessions/sessions', { token: teacher.token, method: 'POST', body });
await assert.rejects(create({ ...assignment, groupIds: [], studentIds: [] }), { status: 422 });
await assert.rejects(create({ ...assignment, groupIds: [], studentIds: [teacher.user.userId] }), fieldErrors(422, ['studentIds']));
await assert.rejects(create({ ...assignment, groupIds: [group.replace('-01-24', '-99-24')], studentIds: [] }), fieldErrors(422, ['groupIds']));
const { sessionId: protectedId } = await create(assignment);
const patch = body => api('sessions/sessions/' + protectedId, { token: teacher.token, method: 'PATCH', body });
await assert.rejects(patch({ groupIds: [], studentIds: [] }), { status: 422 });
await assert.rejects(patch({ studentIds: [randomUUID()] }), fieldErrors(422, ['studentIds']));
assert.equal((await patch({ name: 'Настройки сессии' })).maxAttempts, 2);
assert.equal((await patch({ maxAttempts: null })).maxAttempts ?? null, null);
await until('roster before start', async () => {
  const view = await runtime(teacher.token, protectedId);
  return view.status === 'Scheduled' && view.participants?.length === 2
    && view.participants.every(row => row.eligible && row.submittedAttempts === 0);
});
await assert.rejects(start(learner.token, protectedId), { status: 404 });
await command(teacher.token, protectedId, 'start');
await assert.rejects(patch({ monitoringEnabled: true }), { status: 409 });
const updatedAssignment = await patch({ name: 'Занятие началось' });
assert.ok(updatedAssignment.optionsLocked && !updatedAssignment.monitoringEnabled && updatedAssignment.obfuscationEnabled);
assert.equal(updatedAssignment.maxAttempts ?? null, null);
await until('protected session ready', async () => (await runtime(teacher.token, protectedId)).status === 'Ready');
const invitation = await control(teacher.token, protectedId, 'runs');
await admit(learner.token, invitation.run.joinCode, protectedId);
const questionOpened = await control(teacher.token, protectedId, 'current-question', { position: 0 });
const original = protectedTest.questions[0];
assert.equal(questionOpened.run.question.content, original.content);
const protectedRuntime = await runtime(learner.token, protectedId);
assert.equal(protectedRuntime.run.question ?? null, null);
assert.equal(protectedRuntime.remainingAttempts ?? null, null);
const protectedAttempt = await start(learner.token, protectedId);
assert.ok(protectedAttempt.obfuscationEnabled && !protectedAttempt.monitoringEnabled);
assert.ok(!protectedAttempt.monitoringToken);
const encodedQuestion = protectedAttempt.questions[0];
assert.equal(Buffer.from(encodedQuestion.content, 'base64').toString('utf8'), original.content);
assert.equal(Buffer.from(encodedQuestion.answerPresentation.choices[0].text, 'base64').toString('utf8'), original.choices[0].text);
const unmonitored = await api('test-taking/attempts/' + protectedAttempt.attemptId + '/answers/' + original.questionId +
  '?preload=true&renewMonitoring=true', {token:learner.token,method:'PUT',body:{answer:original.expectedAnswer}});
assert.ok(!unmonitored.monitoringToken);
assert.equal((await read(learner.token, protectedAttempt.attemptId)).questions[0].answer, original.expectedAnswer);
await control(teacher.token, protectedId, 'runs/' + invitation.run.runId + '/finish');
await until('protected attempt submitted', async () => (await read(learner.token, protectedAttempt.attemptId)).finishedAt);
assert.ok(!(await read(learner.token, protectedAttempt.attemptId)).monitoringToken);
const completed = (await runtime(teacher.token, protectedId)).participants.find(row => row.studentId === learner.user.userId);
assert.equal(completed.submittedAttempts, 1);
assert.ok(!completed.attemptId);
await command(teacher.token, protectedId, 'finish');
console.log('Состав до начала, ограничения после старта, настройка мониторинга и выдача вопросов проверены.');
