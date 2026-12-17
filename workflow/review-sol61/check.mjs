import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { writeFile } from 'node:fs/promises';
import { api, origin, register, fakeGroup, command, until, runtime, control, admit, history, publish, openEvents, events } from '../../implementation/checks/platform-api.mjs';

const target = new URL(origin);
const local = new Set(['localhost', '127.0.0.1', '[::1]']);
assert.ok(
  ['http:', 'https:'].includes(target.protocol) && local.has(target.hostname),
  'Use a loopback PLATFORM_URL for the review fixture'
);
const require = createRequire(import.meta.url);
const { firefox } = require(process.env.PLAYWRIGHT_PATH ?? 'playwright');
const group = fakeGroup();
const teacher = await register('Teacher', 'sol61');
const student = await register('Student', 'sol61', group);
const alt = await register('Student', 'sol61_alt', group);
const previous = { kind: 'SingleChoice', blocks: ['Исходный вопрос черновика'], choices: ['Сохранён', 'Удалён'], answer: 1 };
const imported = [
  { kind: 'MultipleChoice', blocks: ['Чётные числа', { code: 'print(2+2)', language: 'python' }, { image: 'diagram.png' }], choices: ['Два', 'Три', 'Четыре'], answer: [1,3], mode: 'Proportional' },
  { kind: 'Matching', blocks: ['Соотнесите формулы'], items: ['Вода', 'Кислород'], choices: [{formula:'O_2'}, {formula:'H_2O'}], answer: [2,1] },
  { kind: 'Classification', blocks: ['Распределите слова'], items: ['Яблоко', 'Молоток'], categories: ['Фрукты', 'Инструменты'], answer: [1,2] },
  { kind: 'Ordering', blocks: ['Упорядочите числа'], choices: ['Десять', 'Два', 'Четыре'], answer: [2,3,1] },
  { kind: 'FreeInput', blocks: ['Введите ответ', {formula:'2+2=4'}, {mermaid:'graph LR\nA[Первый шаг] --> B[Второй шаг]'}], pattern: '^4$' },
];
const serial = (questions) => JSON.stringify({ questions });
const log = { origin:target.origin, viewport:[390,844], accessibleNameFindings:[] };
const folder = new URL('./', import.meta.url);
const browser = await firefox.launch({ headless:true });
async function pageFor(identity, width=390, height=844) {
  const page = await browser.newPage({ viewport:{ width,height }, hasTouch: width < 500 });
  page.setDefaultTimeout(7500);
  await page.addInitScript((data) => {
    sessionStorage.setItem('tthack.identity', JSON.stringify(data));
    if (data.user.role === 'Teacher') {
      Object.defineProperty(navigator, 'clipboard', { configurable: true, value: {
        writeText: async (value) => { window.__copiedPrompt = value; }
      } });
    }
  }, identity);
  return page;
}
const button = (page, name) => page.getByRole('button', {name, exact:true});
const shot = (page, name) => page.screenshot({path: new URL(name + '.png', folder).pathname, animations:'disabled'});
const dimensions = (page) => page.evaluate(() => ({
  viewport:innerWidth, document:document.documentElement.scrollWidth,
  main: Array.from(document.querySelectorAll('main, [role=region]')).map(e => [e.clientWidth,e.scrollWidth])
}));
function responses(page, list) {
  page.on('response', async (r) => {
    if (!/\/api\/test-taking\/attempts\//.test(r.url())) return;
    try {
      const data = await r.json();
      list.push({url:new URL(r.url()).pathname+new URL(r.url()).search, status:r.status(), data});
    } catch {}
  });
}
async function scheduleSession(version, name, protectedPage) {
  const { sessionId } = await api('sessions/sessions', { token:teacher.token, method:'POST', body:{
    name, testId:version, groupIds:[group], studentIds:[], start:{mode:'Manual'}, end:{mode:'Manual'},
    maxAttempts:2, obfuscationEnabled:protectedPage, monitoringEnabled:true
  }});
  await command(teacher.token, sessionId, 'start');
  await until('ready runtime', async () => ['Ready','Running'].includes((await runtime(teacher.token,sessionId)).status));
  return sessionId;
}
function decrypt(packet, unlock) {
  const raw = Buffer.from(packet,'base64');
  return crypto.subtle.importKey('raw', Buffer.from(unlock.key,'base64'), 'AES-GCM', false, ['decrypt']).then(
    key => crypto.subtle.decrypt({name:'AES-GCM',iv:raw.subarray(0,12),additionalData:new TextEncoder().encode(unlock.attemptId + ':' + unlock.position)},key,raw.subarray(12))
  ).then(raw => JSON.parse(new TextDecoder().decode(raw)));
}
async function hiddenStyles(locator) {
  const values = await locator.evaluateAll(elements => elements.map(element => {
    const {width,height} = element.getBoundingClientRect();
    const {position,clipPath,overflow,display,visibility} = getComputedStyle(element);
    return {width,height,position,clipPath,overflow,display,visibility};
  }));
  assert.ok(values.length > 0);
  for (const style of values) {
    assert.equal(style.width,1);
    assert.equal(style.height,1);
    assert.equal(style.position,'absolute');
    assert.equal(style.clipPath,'inset(50%)');
    assert.equal(style.overflow,'hidden');
    assert.notEqual(style.display,'none');
    assert.equal(style.visibility,'visible');
  }
  return values;
}

async function copyState(page, selector) {
  return page.locator(selector).evaluate(node => {
    const eventTypes = ['copy','cut','paste','contextmenu'];
    const events = eventTypes.map(type => new Event(type,{bubbles:true,cancelable:true}));
    for (const code of ['F12','KeyI','PrintScreen','Digit3','KeyA']) events.push(new KeyboardEvent('keydown',{
      bubbles:true,cancelable:true,code,ctrlKey:code==='KeyI',metaKey:code==='Digit3',shiftKey:code==='KeyI'||code==='Digit3'
    }));
    return Object.fromEntries(events.map(event => [event.code ?? event.type, !node.dispatchEvent(event)]));
  });
}
try {
  const editor = await pageFor(teacher);
  await editor.goto(origin+'/drafts/new');
  const create = editor.getByRole('dialog',{name:'Создать тест'});
  await create.getByRole('textbox').fill('Sol 6.1 • разные ответы');
  await button(create,'Импорт JSON').click();
  const dialog = editor.getByRole('dialog',{name:'Импорт JSON'});
  await dialog.waitFor();
  await button(dialog,'Скопировать промпт').click();
  const copied = await editor.evaluate(() => window.__copiedPrompt);
  assert.match(copied,/Мой вопрос или тема\s*$/);
  assert.match(copied,/shuffle \(только для вопросов с вариантами, true для перемешивания\. У FreeInput это поле пропусти\)/);
  log.promptLimitsShuffle = true;
  for (const kind of [previous,...imported].map(q=>q.kind)) assert.ok(copied.includes(kind));
  const source = dialog.locator('#import-source');
  await source.fill('{');
  await dialog.getByRole('alert').getByText(/синтаксис JSON/).waitFor();
  assert.ok(await button(dialog,'Добавить вопросы').isDisabled());
  await source.fill(serial([previous]));
  await button(dialog,'Добавить вопросы').click();
  await dialog.waitFor({state:'hidden'});
  const id = new URL(editor.url()).pathname.split('/').at(-1);
  const draft = () => api('tests-creation/drafts/'+id,{ token:teacher.token });
  let current = await draft();
  assert.equal(current.content.questions.length,1);
  assert.equal(current.content.questions[0].content,'Исходный вопрос черновика');

  await button(editor,'Импорт JSON').click();
  await source.fill(serial([{...imported[1],answer:[1,1]}]));
  await dialog.getByRole('alert').getByText(/повторяется номер/).waitFor();
  await source.fill(serial([{...imported[4], shuffle:false}]));
  await dialog.getByRole('alert').getByText(/Неизвестное поле «shuffle»/).waitFor();
  log.freeInputShuffleRejected = true;
  await source.fill(serial([{...imported[4], pattern:'['}]));
  await button(dialog,'Добавить вопросы').click();
  await dialog.getByRole('alert').getByText(/корректное регулярное выражение/).waitFor();
  assert.deepEqual((await draft()).content,current.content);
  log.regexRejectedByServer = true;
  await source.fill(serial(imported));
  await button(dialog,'Добавить вопросы').click();
  await dialog.getByRole('alert').getByText(/Прикрепите один файл/).waitFor();
  assert.deepEqual((await draft()).content,current.content);
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jYfkAAAAASUVORK5CYII=', 'base64');
  const upload = dialog.getByLabel('Вложения до 16 МиБ каждое');
  await upload.setInputFiles({name:'diagram.png',mimeType:'image/png',buffer:png});
  await button(dialog,'Добавить вопросы').click();
  await dialog.waitFor({state:'hidden'});
  const saved = await draft();
  assert.deepEqual(saved.content.questions.map(q=>q.kind), [previous,...imported].map(q=>q.kind));
  assert.equal(saved.content.questions[0].questionId,current.content.questions[0].questionId);
  assert.equal(saved.content.structure.length,6);
  assert.ok(saved.content.questions[1].contentItems[2].data.file.objectKey);
  log.import = { questions:saved.content.questions.length, slots:saved.content.structure.length };

  await editor.getByText('Главное',{exact:true}).click();
  await editor.getByText('Запретить подозрительные действия',{exact:true}).click();
  log.editorDimensions = await dimensions(editor);
  const heading = editor.getByRole('heading',{level:1,name:/Конструктор теста/});
  await heading.waitFor({state:'attached'});
  log.teacherHiddenHeading = await hiddenStyles(heading);
  log.teacherHeadingAccessible = (await heading.ariaSnapshot()).includes('Конструктор теста');
  assert.equal(log.teacherHeadingAccessible,true);
  await shot(editor,'390-teacher-editor');
  await editor.locator('#navigation').click();
  await editor.getByRole('menuitemradio',{name:'Только вперёд',exact:true}).click();
  await button(editor,'Сохранить').click();
  await until('protected settings saved', async () => {
    const {settings} = (await draft()).content;
    return settings.blockSuspiciousActions && settings.navigation === 'OnlyForward';
  });
  await editor.getByText('Публикация',{exact:true}).click();
  const checked = await draft();
  log.editorSettings = { navigation:checked.content.settings.navigation, block:checked.content.settings.blockSuspiciousActions };
  await button(editor,'Опубликовать тест').click();
  const forwardTest = await until('publication', async () => (await draft()).publication?.publishedVersion);
  log.publication = true;

  let forwardVersion = forwardTest;
  if (checked.content.settings.navigation !== 'OnlyForward' || !checked.content.settings.blockSuspiciousActions) {
    ({testId:forwardVersion} = await publish(teacher.token,{...saved.content,settings:{...saved.content.settings,navigation:'OnlyForward',blockSuspiciousActions:true}}));
  }
  const sessionId = await scheduleSession(forwardVersion,'Sol 6.1 • самостоятельная',true);
  const learner = await pageFor(student);
  const wire = [];
  responses(learner,wire);
  await learner.goto(origin+'/sessions/'+sessionId);
  await button(learner,'Начать тест').tap();
  const q = (n) => learner.getByRole('region',{name:'Вопрос '+n,exact:true});
  await q(1).waitFor();
  const start = await until('browser start', () => wire.find(x => x.url.includes('/start')));
  assert.equal(start.data.questions.length,0);
  assert.equal(start.data.preload.length,6);
  assert.equal(start.data.unlock.position,0);
  const wireWithoutPackets = JSON.stringify({...start.data,preload:null});
  assert.ok(!wireWithoutPackets.includes('Исходный вопрос') && !start.data.unlock.expectedAnswer);
  const questionData = await decrypt(start.data.preload[0],start.data.unlock);
  assert.ok(!questionData.expectedAnswer && !questionData.explanation);
  await assert.rejects(() => decrypt(start.data.preload[1], {...start.data.unlock,position:1}));
  await api('test-taking/attempts/'+start.data.attemptId+'?preload=true',{
    token:alt.token, statuses:[403,404],
  });
  await api('test-taking/attempts/'+start.data.attemptId+'/position?preload=true',{
    method:'PUT', token:student.token, body:{position:2}, statuses:[409],
  });
  log.forwardStart = { keys:1, packets:start.data.preload.length, wrongKeyRejected:true, otherStudentDenied:true, prematureMoveDenied:true };
  log.blocked = await copyState(learner,'h1');
  assert.ok(log.blocked.copy && log.blocked.paste && log.blocked.KeyI && !log.blocked.KeyA);
  log.firstAnswerAccessibility = (await q(1).ariaSnapshot()).split('\n').filter(line=>line.includes('radio')).join('\n');
  assert.match(log.firstAnswerAccessibility,/radio "Сохранён"/);
  log.firstDom = await q(1).evaluate((node) => ({lightText:node.textContent, shadowText:[...node.querySelectorAll('span')].map(e=>e.shadowRoot?.textContent).filter(Boolean)}));
  assert.ok(!log.firstDom.lightText.includes('Исходный вопрос черновика') && log.firstDom.shadowText.includes('Исходный вопрос черновика'));

  function question(page, number) {
    return page.getByRole('region',{name:'Вопрос '+number,exact:true});
  }
  async function namedTap(region, name, fallback) {
    const control = button(region,name);
    if (await control.count()) {
      await control.tap();
    } else {
      log.accessibleNameFindings.push({name, tree:await region.ariaSnapshot()});
      await fallback.tap();
    }
  }
  async function enterAnswer(page, number) {
    const region = question(page,number);
    await region.waitFor();
    if (number === 1) {
      await region.getByRole('radio',{name:'Сохранён',exact:true}).tap();
    } else if (number === 2) {
      await region.getByRole('checkbox',{name:'Два',exact:true}).tap();
      await region.getByRole('checkbox',{name:'Четыре',exact:true}).tap();
    } else if (number === 3) {
      const points = region.locator('button.point');
      await namedTap(region,'Вода',points.nth(0));
      await namedTap(region,'H_2O',points.nth(3));
      await namedTap(region,'Кислород',points.nth(1));
      await namedTap(region,'O_2',points.nth(2));
    } else if (number === 4) {
      const groups = region.locator('button.drop');
      await namedTap(region,'Выбрать Яблоко',region.locator('button[data-item]').first());
      await namedTap(region,'Перенести в группу Фрукты',groups.nth(1));
      await namedTap(region,'Выбрать Молоток',region.locator('button[data-item]').first());
      await namedTap(region,'Перенести в группу Инструменты',groups.nth(2));
    } else if (number === 5) {
      await button(region,'Опустить').first().tap();
      await button(region,'Опустить').nth(1).tap();
    } else {
      const field = region.getByRole('textbox',{name:/Ваш ответ/});
      await field.tap();
      await field.press('4');
    }
  }
  async function saveAnswer(page, number, receipts) {
    const sent = page.waitForResponse(r=>r.request().method()==='PUT'&&r.url().includes('/answers/'));
    await button(page,'Сохранить ответ').tap();
    const rsp = await sent;
    const receipt = await rsp.json();
    assert.equal(rsp.status(),200);
    assert.equal(receipt.answeredCount,number);
    receipts.push({ number,count:receipt.answeredCount,positions:receipt.answeredPositions });
    await page.getByText('Ответ сохранён',{exact:true}).first().waitFor();
  }
  async function move(number) {
    const sent = learner.waitForResponse(r=>r.request().method()==='PUT'&&r.url().includes('/position'));
    await button(learner,'Далее').tap();
    const result = await (await sent).json();
    assert.ok(!result.preload && result.questions.length === 0);
    assert.equal(result.unlock.position,number-1);
    await q(number).waitFor();
  }
  log.forwardReceipts = [];
  for (const number of [1,2,3,4,5]) {
    if (number > 1) await move(number);
    await enterAnswer(learner,number);
    if (number === 2) {
      await q(2).locator('.cm-content').getByText('print(2+2)',{exact:true}).waitFor();
      log.secondDom = await q(2).evaluate(node=>({
        codeInLight:node.textContent.includes('print(2+2)'),
        image:!!node.querySelector('img'),
        codeInShadow:[...node.querySelectorAll('div')].some(element=>element.shadowRoot?.textContent?.includes('print(2+2)'))
      }));
      assert.equal(log.secondDom.codeInLight,false);
      assert.equal(log.secondDom.codeInShadow,true);
    }
    await saveAnswer(learner,number,log.forwardReceipts);
    if (number === 3 || number === 4) {
      log.auxiliaryTextLayout ??= {};
      log.auxiliaryTextLayout[number] = await hiddenStyles(q(number).locator('.visually-hidden'));
      await shot(learner,'390-student-answer'+number);
    }
    if (number === 3) {
      log.matchingDom = await q(3).evaluate(node=>[...node.querySelectorAll('.point')].map(e=>({
        rawLabel:e.hasAttribute('aria-label'), reference:e.hasAttribute('aria-labelledby')
      })));
      log.matchingAccessibility = (await q(3).ariaSnapshot()).split('\n').filter(line=>line.includes('button') && line.includes('Пара'));
      assert.ok(log.matchingDom.every(label=>!label.rawLabel && label.reference));
    }
    if (number === 4) {
      log.classificationDom = await q(4).evaluate(node=>[...node.querySelectorAll('button[data-item],button.drop')].map(e=>({
        rawLabel:e.hasAttribute('aria-label'), reference:e.hasAttribute('aria-labelledby')
      })));
      log.classificationAccessibility = (await q(4).ariaSnapshot()).split('\n').filter(line=>line.includes('button') && (line.includes('Выбрать') || line.includes('Перенести')));
      assert.ok(log.classificationDom.every(label=>!label.rawLabel && label.reference));
    }
  }
  await move(6);
  await enterAnswer(learner,6);
  const free = q(6).getByRole('textbox',{name:/Ваш ответ/});
  await learner.setViewportSize({width:844,height:390});
  assert.equal(await free.inputValue(),'4');
  await free.scrollIntoViewIfNeeded();
  await learner.setViewportSize({width:390,height:440});
  await free.scrollIntoViewIfNeeded();
  log.shortViewport = await dimensions(learner);
  await learner.setViewportSize({width:390,height:844});
  await learner.reload();
  await q(6).waitFor();
  assert.equal(await free.inputValue(),'4');
  await q(6).locator('math').waitFor();
  await q(6).getByText('Первый шаг',{exact:true}).waitFor();
  log.richDom = await q(6).evaluate(node => ({
    mathInLight:!!node.querySelector('math'),
    diagramInLight:node.textContent.includes('Первый шаг'),
    mathInShadow:[...node.querySelectorAll('div')].some(e=>e.shadowRoot?.querySelector('math')),
    diagramInShadow:[...node.querySelectorAll('div')].some(e=>e.shadowRoot?.textContent?.includes('Первый шаг'))
  }));
  assert.deepEqual(log.richDom,{mathInLight:false,diagramInLight:false,mathInShadow:true,diagramInShadow:true});
  await learner.context().setOffline(true);
  try {
    const failed = learner.waitForEvent('requestfailed',{ predicate:r=>r.url().includes('/answers/') });
    await button(learner,'Сохранить ответ').tap();
    const request = await failed;
    assert.equal(await free.inputValue(),'4');
    await q(6).getByText('Ответ сохранён',{exact:true}).waitFor({state:'hidden'});
    log.forwardOffline = { retainedInput:true, error:request.failure()?.errorText };
  } finally {
    await learner.context().setOffline(false);
  }
  await saveAnswer(learner,6,log.forwardReceipts);
  log.forwardOffline.retrySaved = true;
  log.forwardDimensions = await dimensions(learner);
  await button(learner,'Сдать работу').tap();
  const confirmation = learner.getByRole('dialog');
  log.submissionText = await confirmation.innerText();
  await button(confirmation,'Сдать работу').tap();
  await until('saved grade',async()=> (await history(student.token)).find(row=>row.sessionId===sessionId && row.grade?.score===6));
  log.forwardScore = 6;
  log.afterSubmission = await copyState(learner,'h1');

  const {testId:managedVersion} = await publish(teacher.token,{...saved.content,name:'Sol 6.1 • управляемый',
    settings:{...saved.content.settings,navigation:'SharedAndControlled',blockSuspiciousActions:false,attemptDurationSeconds:null}});
  const managed = await scheduleSession(managedVersion,'Sol 6.1 • управляемая',true);
  const waiting = (await control(teacher.token,managed,'runs')).run;
  await admit(alt.token,waiting.joinCode,managed);
  const guided = await pageFor(alt);
  await guided.addInitScript(() => {
    const realFetch = window.fetch;
    window.__splitStream = new AbortController();
    window.fetch = (input, options) => {
      const url = new URL(input instanceof Request ? input.url : input, location.origin);
      if (!url.pathname.endsWith('/events')) return realFetch(input,options);
      const signals = [window.__splitStream.signal];
      if (options?.signal) signals.push(options.signal);
      return realFetch(input,{...options,signal:AbortSignal.any(signals)});
    };
  });
  const managedWire = [];
  responses(guided,managedWire);
  await guided.goto(origin+'/sessions/'+managed);
  await control(teacher.token,managed,'current-question',{position:0});
  await guided.getByRole('region',{name:'Вопрос 1',exact:true}).waitFor();
  const managedStart = await until('managed browser start',()=>managedWire.find(x=>x.url.includes('/start')));
  assert.equal(managedStart.data.preload.length,6);
  assert.ok(managedStart.data.monitoringToken);
  assert.equal(managedStart.data.unlock.position,0);
  log.managedUnrestricted = await copyState(guided,'h1');
  assert.equal(log.managedUnrestricted.copy,false);
  const observe = guided.waitForEvent('request', { predicate:r=>r.url().includes('/monitoring-events'), timeout:15000 }).catch(()=>null);
  log.managedReceipts = [];
  await enterAnswer(guided,1);
  await saveAnswer(guided,1,log.managedReceipts);
  const observer = new AbortController();
  const timeout = setTimeout(()=>observer.abort(),18000);
  let keyFrame;
  try {
    const stream = events(await openEvents(alt.token,managed,observer.signal,true));
    const first = await stream.next();
    assert.ok(first.value?.stateVersion);
    await control(teacher.token,managed,'current-question',{position:1});
    for await (const event of stream) {
      if (event.unlock?.position === 1) {
        keyFrame = event;
        break;
      }
    }
  } finally {
    observer.abort();
    clearTimeout(timeout);
  }
  await guided.getByRole('region',{name:'Вопрос 2',exact:true}).waitFor();
  assert.ok(keyFrame?.unlock.key && !keyFrame?.unlock.expectedAnswer);
  assert.ok(!keyFrame.run.question && !keyFrame.preload);
  assert.equal(keyFrame.unlock.attemptId,managedStart.data.attemptId);
  const disclosed = await decrypt(managedStart.data.preload[1], keyFrame.unlock);
  assert.equal(disclosed.position,1);
  log.managed = { packets:6, ssePosition:keyFrame.unlock.position, monitoringRequest:!!(await observe) };
  await guided.reload();
  await question(guided,2).waitFor();
  log.managedRecovery = true;
  await enterAnswer(guided,2);
  await saveAnswer(guided,2,log.managedReceipts);
  await guided.context().setOffline(true);
  try {
    await guided.evaluate(() => {
      window.__splitStream.abort();
      window.__splitStream = new AbortController();
    });
    const failed = guided.waitForEvent('requestfailed',{ predicate:r=>r.url().includes('/events?') });
    const failure = (await failed).failure();
    await control(teacher.token,managed,'current-question',{position:2});
    await new Promise(resolve=>setTimeout(resolve,3000));
    const retainedQuestion = await question(guided,2).isVisible();
    assert.equal(retainedQuestion,true);
    assert.equal(await question(guided,3).isVisible(),false);
    log.managedOffline = { retainedQuestion, error:failure?.errorText };
  } finally {
    await guided.context().setOffline(false);
  }
  const reconnectedAt = Date.now();
  await question(guided,3).waitFor({timeout:18000});
  log.managedOffline.nextQuestionRestored = true;
  log.managedOffline.recoveryMs = Date.now()-reconnectedAt;
  for (const number of [3,4,5,6]) {
    if (number > 3) await control(teacher.token,managed,'current-question',{position:number-1});
    await enterAnswer(guided,number);
    await saveAnswer(guided,number,log.managedReceipts);
  }
  await shot(guided,'390-managed-answer6');
  await button(guided,'Сдать работу').tap();
  await button(guided.getByRole('dialog'),'Сдать работу').tap();
  await until('managed grade',async()=> (await history(alt.token)).find(row=>row.sessionId===managed && row.grade?.score===6));
  log.managedScore = 6;
  assert.deepEqual(log.accessibleNameFindings,[]);
  await control(teacher.token,managed,'runs/'+waiting.runId+'/finish');
  await command(teacher.token,managed,'finish');
  await command(teacher.token,sessionId,'finish');
} finally {
  await writeFile(new URL('results.json',folder),JSON.stringify(log,null,2)+'\n');
  await browser.close();
}
