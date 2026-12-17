import { createRequire } from "node:module";
import { randomUUID } from "node:crypto";
import { setTimeout as wait } from "node:timers/promises";
import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
const {
  api,
  command,
  fakeGroup,
  origin,
  publish,
  register,
  runtime,
  schedule,
  start,
  submit,
  testSpec,
  until,
} = await import("./platform-api.mjs");
assert.ok(
  ["localhost", "127.0.0.1"].includes(new URL(origin).hostname),
  "Local test instance only",
);
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
const dir = process.env.CHECK_SCREENSHOTS;
if (dir) mkdirSync(dir, { recursive: true });
const group = fakeGroup();
const browser = await firefox.launch();
try {
  await until(
    "metrics backend",
    async () =>
      (await fetch(origin + "/api/sessions/metrics")).status === 401 &&
      (await fetch(origin + "/api/test-taking/metrics")).status === 401,
    70000,
  );
  const acc = (role, label) =>
    register(role, label, group, { password: randomUUID() });
  const [teacher, other, a, b] = await Promise.all([
    acc("Teacher", "m"),
    acc("Teacher", "s"),
    acc("Student", "a"),
    acc("Student", "b"),
  ]);
  const { token } = teacher;
  console.log("accounts created");
  const page = await browser.newPage({
    locale: "ru-RU",
    viewport: { width: 1440, height: 940 },
  });
  page.on("pageerror", (err) => console.error(err.message.slice(0, 200)));
  page.on("dialog", async (d) => {
    console.error("Unexpected native dialog");
    await d.dismiss();
    process.exitCode = 1;
  });
  page.setDefaultTimeout(6000);
  await page.addInitScript(
    (identity) =>
      sessionStorage.setItem("tthack.identity", JSON.stringify(identity)),
    teacher,
  );
  await page.goto(origin + "/metrics");
  const heading = page.getByRole("heading", { name: "Продуктовые метрики" });
  const shot = async (name, width = 1440) => {
    await page.setViewportSize({
      width,
      height: width === 1440 ? 960 : width === 820 ? 1090 : 844,
    });
    await wait(180);
    if (dir)
      await page.screenshot({
        path: dir + "/metrics-" + name + "-" + width + ".png",
        fullPage: true,
      });
    assert.equal(
      await page.evaluate(
        () => document.documentElement.scrollWidth > window.innerWidth,
      ),
      false,
    );
  };
  await heading.waitFor();
  assert.equal(await page.getByText("Нет данных", { exact: true }).count(), 3);
  await shot("empty");
  for (const service of ["sessions", "test-taking"])
    await api(service + "/metrics", { token: a.token, statuses: [403] });
  const source = await publish(
    other.token,
    testSpec("FreeNavigation", "источник", { questions: 1 }),
  );
  const bank = (await api("tests-storage/question-bank", { token })).find(
    (x) => x.testId === source.testId,
  );
  assert.equal(bank.question.bankSource.testId, source.testId);
  const spec = testSpec("FreeNavigation", "контроль", { questions: 4 });
  spec.name = "Практикум по алгоритмам";
  spec.questions[0] = {
    ...bank.question,
    questionId: spec.questions[0].questionId,
    content: "Изменённый вопрос",
  };
  const draft = await api("tests-creation/drafts", {
    token,
    method: "POST",
    body: { name: spec.name },
  });
  const path = "tests-creation/drafts/" + draft.draftTestId;
  const save = (revision, body) =>
    api(path + "?revision=" + revision, { token, method: "PUT", body });
  const extra = { ...bank.question, questionId: randomUUID() };
  const withExtra = await save(1, {
    ...spec,
    questions: [...spec.questions, extra],
  });
  const ready = await save(withExtra.revision, spec);
  const pub = async (rev) => {
    await api(path + "/publish?revision=" + rev, { token, method: "POST" });
    return until("publication", async () => {
      const p = (await api(path, { token })).publication;
      return p?.draftRevision === rev && p.publishedVersion;
    });
  };
  const id = await pub(ready.revision);
  const next = await save(ready.revision, {
    ...spec,
    name: "Практикум по алгоритмам 2",
  });
  const version = await pub(next.revision);
  await wait(3200);
  const { sessionId } = await schedule(
    token,
    version,
    group,
    "Разбор алгоритмов",
  );
  await command(token, sessionId, "start");
  await until(
    "started",
    async () => (await runtime(a.token, sessionId)).canStart,
  );
  const first = await start(a.token, sessionId);
  await submit(a.token, first.attemptId);
  await Promise.all([start(a.token, sessionId), start(b.token, sessionId)]);
  await command(token, sessionId, "finish");
  const cancelled = await schedule(token, id, group, "Отмена");
  await command(token, cancelled.sessionId, "cancel");
  await until(
    "closed",
    async () => (await api("test-taking/metrics", { token })).length === 1,
  );
  const [tests, sessions] = await Promise.all([
    api("sessions/metrics", { token }),
    api("test-taking/metrics", { token }),
  ]);
  console.log(
    "counts",
    tests.length,
    sessions.length,
    tests[0]?.bankCount,
    tests[0]?.questionCount,
    sessions[0]?.accepted,
    sessions[0]?.started,
  );
  assert.equal(tests.length, 1);
  assert.equal(sessions.length, 1);
  assert.equal(tests[0].bankCount, 1);
  assert.equal(tests[0].questionCount, 4);
  assert.equal(sessions[0].started, 2);
  assert.equal(sessions[0].accepted, 2);
  assert.equal(sessions[0].sessionId, sessionId);
  for (const [service, key] of [
    ["sessions", id],
    ["test-taking", sessionId],
  ])
    await api(service + "/metrics/" + key, {
      token: other.token,
      method: "PUT",
      body: { pilot: true },
      statuses: [404],
    });
  const t =
    (Date.parse(tests[0].assignedAt) - Date.parse(tests[0].draftCreatedAt)) /
    60000;
  const old = Math.max(0.01, Math.round((t / 0.7) * 100) / 100);
  const change = ((t - old) / old) * 100;
  console.log("decision", t, old, change);
  await page.getByRole("button", { name: "Обновить" }).click();
  await page.getByText("25 %", { exact: true }).waitFor();
  await page.getByText("100 %", { exact: true }).waitFor();
  await shot("no-baseline");
  const row = page.locator("main form").first();
  await row.locator("input[type=text]").fill("0");
  await row.locator("[role=alert]").waitFor();
  await row.locator("input[type=text]").fill(String(old).replace(".", ","));
  await row.getByRole("button").click();
  await row.getByRole("button", { name: "Сохранено" }).waitFor();
  await page.reload();
  await heading.waitFor();
  assert.equal(
    (await api("sessions/metrics", { token }))[0].baselineMinutes,
    old,
  );
  const expected =
    new Intl.NumberFormat("ru", { maximumFractionDigits: 2 }).format(change) +
    " %";
  await page.getByText(expected, { exact: true }).waitFor();
  await page.getByText(/Закрытые сессии ·/).click();
  for (const width of [1440, 820, 390]) await shot("control", width);
  await page.getByRole("radio", { name: "Пилот" }).check();
  await wait(180);
  assert.equal(await page.getByText("Нет данных", { exact: true }).count(), 3);
  await shot("separate-pilot");
  for (const r of await page.locator("main form").all()) {
    await r.getByRole("checkbox").check();
    await r.getByRole("button").click();
    await r.getByRole("button", { name: "Сохранено" }).waitFor();
  }
  await page.getByText("25 %", { exact: true }).waitFor();
  await page.getByText("100 %", { exact: true }).waitFor();
  await page.reload();
  await heading.waitFor();
  assert.equal(await page.getByText("Нет данных", { exact: true }).count(), 3);
  await page.getByRole("radio", { name: "Пилот" }).check();
  await page.getByText(expected, { exact: true }).waitFor();
  await page
    .getByRole("combobox", { name: "Период" })
    .selectOption({ label: "За 7 дней" });
  await page.getByText("25 %", { exact: true }).waitFor();
  await page.getByText(/Закрытые сессии ·/).click();
  for (const r of await page.locator("main form").all()) {
    await r.getByRole("checkbox").uncheck();
    await r.getByRole("button").click();
    await r.getByRole("button", { name: "Сохранено" }).waitFor();
  }
  await page.getByRole("radio", { name: "Прогоны" }).check();
  await row.locator("input[type=text]").fill("");
  await row.getByRole("button").click();
  await row.getByRole("button", { name: "Сохранено" }).waitFor();
  assert.equal(
    (await api("sessions/metrics", { token }))[0].baselineMinutes,
    null,
  );
  if (dir)
    writeFileSync(
      dir + "/metrics-check.json",
      JSON.stringify(
        {
          environment: origin,
          synthetic: true,
          tests: tests.length,
          firstQuestions: 4,
          fromBank: 1,
          republicationExcluded: true,
          removedBankQuestionExcluded: true,
          minutes: t,
          baseline: old,
          expectedChange: expected,
          matched: true,
          attempts: 3,
          uniqueStarted: 2,
          accepted: 2,
          manual: 1,
          automatic: 2,
          cancelledExcluded: true,
          studentForbidden: true,
          otherTeacherPutForbidden: true,
          isolatedPilot: true,
          pilotChangesPersistedAndRestored: true,
          clearedBaseline: true,
          periodChecked: true,
          widths: [1440, 820, 390],
        },
        null,
        2,
      ),
    );
  console.log("PASSED");
} finally {
  await browser.close();
}
