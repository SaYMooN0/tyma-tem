import { createRequire } from "node:module";
import { mkdir, writeFile } from "node:fs/promises";
import assert from "node:assert/strict";
import {
  api,
  command,
  fakeGroup,
  origin,
  publish,
  register,
  runtime,
  save,
  schedule,
  start,
  submit,
  testSpec,
  until,
} from "./platform-api.mjs";
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
assert.ok(
  ["localhost", "127.0.0.1"].includes(new URL(origin).hostname),
  "Local test instance only",
);
const dir = process.env.CHECK_SCREENSHOTS;
if (dir) await mkdir(dir, { recursive: true });
const group = fakeGroup();
const t = await register("Teacher", "grading");
const students = await Promise.all(
  ["Задачкин", "Кодировкин"].map((lastName, i) =>
    register("Student", "review" + i, group, {
      lastName,
      firstName: "Антон",
      middleName: "Тестович",
    }),
  ),
);
const spec = testSpec("FreeNavigation", "знаний", {
  manual: true,
  questions: 12,
});
for (const index of [7, 10]) {
  const prior = spec.questions[index];
  spec.questions[index] = {
    ...spec.questions[1],
    questionId: prior.questionId,
    content: prior.content,
  };
}
const { testId, draftTestId } = await publish(t.token, spec);
const { sessionId } = await schedule(
  t.token,
  testId,
  group,
  "Математика · Проверка работ",
);
await command(t.token, sessionId, "start");
const ids = await Promise.all(
  students.map(async (s) => {
    await until(
      "start",
      async () => (await runtime(s.token, sessionId)).canStart,
    );
    const { attemptId } = await start(s.token, sessionId);
    for (const q of spec.questions)
      await save(
        s.token,
        attemptId,
        q.questionId,
        q.expectedAnswer ?? "Развёрнутый ответ студента",
      );
    await submit(s.token, attemptId);
    await until("ready", () =>
      api("grading/attempts/" + attemptId + "/grading", { token: t.token }),
    );
    return attemptId;
  }),
);
const browser = await firefox.launch();
const errors = [],
  dialogs = [],
  events = [];
const shot = async (page, name) =>
  dir &&
  page.screenshot({
    animations: "disabled",
    path: dir + "/grading-" + name + ".png",
  });
async function init(identity = t) {
  const context = await browser.newContext({
    locale: "ru-RU",
    viewport: { width: 1440, height: 940 },
  });
  context.setDefaultTimeout(7500);
  await context.addInitScript(
    (user) => sessionStorage.setItem("tthack.identity", JSON.stringify(user)),
    identity,
  );
  context.on("dialog", async (d) => {
    dialogs.push(d.type());
    await d.accept();
  });
  context.on("pageerror", (e) => errors.push(e.message));
  return context;
}
const path = origin + "/sessions/" + sessionId + "/results?attempt=";
const spin = (p) => ({
  nth: (i) => p.locator('[id="' + spec.questions[i].questionId + '"]'),
});
const btn = (p, name) => p.getByRole("button", { name, exact: true });
try {
  const ctx = await init();
  let p = await ctx.newPage();
  p.on("pageerror", (e) => errors.push(e.message));
  await p.goto(path + ids[0]);
  await spin(p).nth(1).fill("0.5");
  await spin(p).nth(7).fill("0");
  await spin(p).nth(10).fill("0.5");
  for (const [width, height] of [
    [1440, 940],
    [810, 920],
    [390, 844],
  ]) {
    await p.setViewportSize({ width, height });
    await spin(p)
      .nth(1)
      .evaluate((e) => e.scrollIntoView({ block: "center" }));
    await p.waitForTimeout(300);
    await shot(p, "dirty-" + width);
    const fit = await p.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    );
    events.push({ width, fit });
    assert.ok(fit);
  }
  await p.reload();
  await spin(p).nth(1).waitFor();
  events.push({ reload: await spin(p).nth(1).inputValue() });
  {
    assert.equal(await spin(p).nth(1).inputValue(), "0.5");
    await btn(p, "Посмотреть изменения").click();
    await p.getByRole("dialog", { name: "Изменения баллов" }).waitFor();
    await shot(p, "review");
    await btn(p, "Откатить изменение в вопросе 8").click();
    assert.equal(await spin(p).nth(7).inputValue(), "");
    events.push({ singleUndo: true });
    await p.keyboard.press("Escape");
    await spin(p).nth(7).fill("0");
    await p.close();
    p = await ctx.newPage();
    p.on("pageerror", (e) => errors.push(e.message));
    await p.goto(path + ids[0]);
    assert.equal(await spin(p).nth(10).inputValue(), "0.5");
    await p.route("**/grades", (r) => r.abort(), { times: 1 });
    await btn(p, "Сохранить").click();
    await btn(p, "Повторить").waitFor();
    await shot(p, "failed");
    const write = p.waitForResponse((r) => r.url().endsWith("/grades"));
    await btn(p, "Повторить").click();
    assert.equal((await write).status(), 200);
    await p.getByText("Сохранено", { exact: true }).waitFor();
    events.push({ closedTabRecovery: true, retry: true });
    await btn(p, "Следующая работа").click();
    await p.waitForURL(path + ids[1]);
    await spin(p).nth(1).waitFor();
    await p.goBack();
    await p.waitForURL(path + ids[0]);
    await p.waitForFunction(
      (id) => document.getElementById(id)?.value === "0",
      spec.questions[7].questionId,
    );
    assert.equal(await spin(p).nth(7).inputValue(), "0");
    assert.equal(await spin(p).nth(10).inputValue(), "0.5");
    events.push({ nextAndBack: true });
    await spin(p).nth(7).fill("0.25");
    await btn(p, "Сохранить и дальше").click();
    await p.waitForURL(path + ids[1]);
    const confirmed = await api("grading/attempts/" + ids[0] + "/grading", {
      token: t.token,
    });
    assert.equal(confirmed.questions[7].score, 0.25);
    events.push({ saveAndContinue: true });
  }
  await p.goto(origin + "/drafts/" + draftTestId);
  await p.locator("#test-name").fill("Проверка восстановления");
  await p.waitForTimeout(400);
  await shot(p, "draft");
  await p.reload();
  const main = await p.locator("#test-name").inputValue();
  events.push({ draftRestored: main === "Проверка восстановления" });
  assert.equal(main, "Проверка восстановления");
  {
    await p.goto(
      origin +
        "/drafts/" +
        draftTestId +
        "?tab=questions&question=" +
        spec.questions[0].questionId,
    );
    await p.getByLabel("Максимальный балл").fill("3");
    await p.reload();
    assert.equal(await p.getByLabel("Максимальный балл").inputValue(), "3");
    await shot(p, "question-recovered");
    events.push({ questionRestored: true });
    await p.goto(origin + "/sessions/new?testId=" + testId);
    await p.locator("#session-name").fill("Настройки занятия");
    await p.reload();
    assert.equal(
      await p.locator("#session-name").inputValue(),
      "Настройки занятия",
    );
    await shot(p, "assignment-recovered");
    events.push({ assignmentRestored: true });
    await p.goto(path + ids[1]);
    await spin(p).nth(1).fill("2");
    await btn(p, "Сохранить").click();
    await p.getByText(/Укажите баллы от 0 до 1/).waitFor();
    await spin(p).nth(1).fill("0.5");
    await spin(p).nth(7).fill("0.75");
    await spin(p).nth(10).fill("0.25");
    await api("grading/attempts/" + ids[1] + "/grades", {
      method: "PUT",
      token: t.token,
      body: {
        revision: 0,
        questionGrades: [
          { questionId: spec.questions[1].questionId, score: 1 },
        ],
      },
    });
    await p.reload();
    await btn(p, "Принять с сервера").waitFor();
    await shot(p, "conflict");
    await btn(p, "Принять с сервера").click();
    assert.equal(await spin(p).nth(7).inputValue(), "0.75");
    assert.equal(await spin(p).nth(1).inputValue(), "1");
    await p.keyboard.press("Control+s");
    await p.getByText("Сохранено", { exact: true }).waitFor();
    events.push({ invalidGuard: true, conflictResolved: true, shortcut: true });
    const student = await init(students[0]);
    const sp = await student.newPage();
    sp.on("pageerror", (e) => errors.push(e.message));
    await sp.goto(origin + "/history");
    await sp.getByText("Математика · Проверка работ").first().waitFor();
    assert.equal(await sp.getByRole("spinbutton").count(), 0);
    await shot(sp, "student-history");
    await sp
      .getByRole("link", { name: /Открыть ответы/ })
      .first()
      .click();
    await sp.getByText("Ваш ответ", { exact: true }).waitFor();
    await sp.getByLabel("Перейти к вопросу").selectOption({ index: 1 });
    assert.equal(await sp.getByRole("spinbutton").count(), 0);
    assert.equal(await btn(sp, "Сохранить").count(), 0);
    events.push({ studentReadOnly: true });
    await shot(sp, "student-review");
    const started = await start(students[0].token, sessionId);
    await sp.goto(origin + "/sessions/" + sessionId);
    await btn(sp, "Далее").click();
    await sp.locator("textarea").fill("Сохранённый локально ответ");
    await sp.reload();
    assert.equal(
      await sp.locator("textarea").inputValue(),
      "Сохранённый локально ответ",
    );
    await shot(sp, "student-restored");
    events.push({ studentResponseRestored: true });
    const back = sp.getByRole("link", { name: "Все сессии", exact: true });
    await back.click();
    await btn(sp, "Вернуться").click();
    assert.equal(await sp.locator("textarea").inputValue(), "Сохранённый локально ответ");
    await back.click();
    await btn(sp.getByRole("dialog"), "Выйти").click();
    await sp.waitForURL(/\/assignments/);
    await sp.goto(origin + "/sessions/" + sessionId);
    assert.equal(await sp.locator("textarea").inputValue(), "Сохранённый локально ответ");
    events.push({ studentExitAndResume: true });
    await sp.route("**/answers/**", (r) => r.abort(), { times: 1 });
    await btn(sp, "Сохранить ответ").click();
    await btn(sp, "Повторить сохранение").waitFor();
    assert.equal(
      await sp.locator("textarea").inputValue(),
      "Сохранённый локально ответ",
    );
    await btn(sp, "Повторить сохранение").click();
    await sp.getByText("Ответ сохранён", { exact: true }).waitFor();
    await submit(students[0].token, started.attemptId);
    await until("attempt", () =>
      api("grading/attempts/" + started.attemptId + "/grading", {
        token: t.token,
      }),
    );
    await api("grading/attempts/" + started.attemptId + "/grades", {
      method: "PUT",
      token: t.token,
      body: {
        revision: 0,
        questionGrades: [
          { questionId: spec.questions[1].questionId, score: 1 },
        ],
      },
    });
    await until("2 grades", async () => {
      const report = await api("results/sessions/" + sessionId + "/results", {
        token: t.token,
      });
      return (
        report.participants
          .find((x) => x.studentId === students[0].user.userId)
          ?.attempts.filter((x) => x.grade).length === 2
      );
    });
    await p.goto(origin + "/sessions/" + sessionId + "/results");
    await p.getByRole("button", { name: /^Попытки · 2/ }).click();
    await btn(p, "Выбрать для итога").click();
    await btn(p, "Зачесть попытку").waitFor();
    await shot(p, "replacement");
    await btn(p, "Вернуться").click();
    events.push({ confirmReplacement: true });
    await p.goto(path + ids[1]);
    await spin(p).nth(1).waitFor();
    await p.evaluate(() => {
      Storage.prototype.setItem = function () {
        throw new Error("Quota");
      };
    });
    await spin(p).nth(1).fill("0.75");
    await btn(p, "Вернуться к ведомости").click();
    await btn(p, "Выйти без сохранения").waitFor();
    await shot(p, "quota");
    await btn(p, "Вернуться").click();
    assert.equal(await spin(p).nth(1).inputValue(), "0.75");
    events.push({ quotaGuard: true });
    assert.deepEqual(dialogs, []);
  }

  assert.deepEqual(errors, []);
} catch (e) {
  for (const c of browser.contexts())
    for (const tab of c.pages())
      console.log((await tab.locator("body").innerText()).slice(-400));
  throw e;
} finally {
  console.log(JSON.stringify({ dialogs, events, errors }));
  if (dir)
    await writeFile(
      dir + "/grading-check.json",
      JSON.stringify({ dialogs, events, errors }, null, 2),
    );
  await browser.close();
}
