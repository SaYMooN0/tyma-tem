import { createRequire } from "node:module";
import { writeFile } from "node:fs/promises";
import assert from "node:assert/strict";
import { fileURLToPath } from "node:url";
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
} from "../implementation/checks/platform-api.mjs";

if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname))
  throw new Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
const group = fakeGroup();
const teacher = await register("Teacher", "grade");
const learner = await register("Student", "grade", group, {
  firstName: "Павел",
  lastName: "Ларионов",
  middleName: "Николаевич",
});
const spec = testSpec("FreeNavigation", "проверка", { manual: true });
const { testId } = await publish(teacher.token, spec);
const { sessionId } = await schedule(
  teacher.token,
  testId,
  group,
  "Оценивание · две вкладки",
);
await command(teacher.token, sessionId, "start");
await until(
  "открытие",
  async () => (await runtime(learner.token, sessionId)).canStart,
);
const { attemptId } = await start(learner.token, sessionId);
await save(
  learner.token,
  attemptId,
  spec.questions[0].questionId,
  spec.questions[0].choices[0].id,
);
for (let i = 0; i < 49; i++)
  await save(
    learner.token,
    attemptId,
    spec.questions[1].questionId,
    "Правка " + i,
  );
await submit(learner.token, attemptId);
const token = teacher.token;
const card = () => api("grading/attempts/" + attemptId + "/grading", { token });
const initial = await until("работа", card);
assert.equal(initial.revision, 0, "Стенд должен поддерживать версию карточки");
const put = (revision, score, status) =>
  api("grading/attempts/" + attemptId + "/grades", {
    token,
    method: "PUT",
    body: {
      revision,
      questionGrades: [{ questionId: spec.questions[1].questionId, score }],
    },
    statuses: [status],
  });
const summary = { missingRevision: await put(undefined, 1, 422) };
const browser = await firefox.launch();
const url = origin + "/sessions/" + sessionId;
const errors = [];
const context = async () => {
  const page = await browser.newPage({
    viewport: { width: 320, height: 680 },
    hasTouch: true,
    locale: "ru-RU",
  });
  page.setDefaultTimeout(12000);
  page.on("pageerror", (err) => errors.push(err.message));
  await page.addInitScript(
    (identity) =>
      sessionStorage.setItem("tthack.identity", JSON.stringify(identity)),
    teacher,
  );
  return page;
};
const field = (page) => page.getByRole("spinbutton").last();
async function saveScore(page) {
  const request = page.waitForResponse(
    (r) => r.url().endsWith("/grades") && r.request().method() === "PUT",
  );
  await page
    .getByRole("button", { name: "Сохранить баллы", exact: true })
    .tap();
  return (await request).status();
}
try {
  const [first, second, clean] = await Promise.all([
    context(),
    context(),
    context(),
  ]);
  await first.goto(url + "/journal");
  await first.getByRole("button", { name: "Далее", exact: true }).tap();
  await first.getByText("Страница 2 из 2").waitFor();
  const link = first.locator("ol a.student").first();
  const expected = await link.getAttribute("id");
  await link.tap();
  await first.getByRole("link", { name: "Все участники" }).tap();
  await first.getByText("Страница 2 из 2").waitFor();
  await first.waitForFunction(
    (id) => document.activeElement?.id === id,
    expected,
  );
  summary.journalPage = 2;
  summary.focusRestored = true;
  await Promise.all(
    [first, second, clean].map(async (page) => {
      await page.goto(url + "/results?attempt=" + attemptId);
      await field(page).waitFor();
      assert.equal(await field(page).inputValue(), "");
    }),
  );
  await field(first).fill("1");
  await field(second).fill("0");
  assert.equal(await saveScore(first), 200);
  summary.stalePut = await saveScore(second);
  assert.equal(summary.stalePut, 409);
  await second.getByText(/На сервере 1 · У вас 0/).waitFor();
  assert.equal(await field(second).inputValue(), "0");
  assert.equal((await card()).grade.score, 2);
  assert.ok(
    await second.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  );
  await second.screenshot({
    path: fileURLToPath(
      new URL("./screenshots/grading-conflict.png", import.meta.url),
    ),
  });
  await clean.evaluate(() => window.dispatchEvent(new Event("online")));
  await until(
    "возврат в чистую вкладку",
    async () => (await field(clean).inputValue()) === "1",
    5000,
  );
  summary.cleanTab = await field(clean).inputValue();
  await second.getByRole("button", { name: "Оставить мои баллы" }).tap();
  assert.equal((await card()).grade.score, 2);
  assert.equal(await saveScore(second), 200);
  assert.equal((await card()).grade.score, 1);
  summary.retry = await put(1, 0, 200);
  summary.lateWrite = await put(1, 1, 409);
  const updated = await card();
  assert.equal(updated.revision, 2);
  assert.equal(updated.grade.version, 2);
  assert.equal(updated.grade.score, 1);
  await field(first).fill("0.5");
  await first.evaluate(() => window.dispatchEvent(new Event("online")));
  await first.getByText(/На сервере 0 · У вас 0.5/).waitFor();
  await first.getByRole("button", { name: "Принять с сервера" }).tap();
  assert.equal(await field(first).inputValue(), "0");
  assert.equal((await card()).revision, 2);
  assert.deepEqual(errors, []);
  const report = {
    browser: "Firefox " + browser.version(),
    viewport: first.viewportSize(),
    ...summary,
    revision: updated.revision,
    gradeVersion: updated.grade.version,
    errors,
  };
  await writeFile(
    new URL("./screenshots/grading-race.json", import.meta.url),
    JSON.stringify(report, null, 2) + "\n",
  );
  console.log(report);
} catch (error) {
  for (const ctx of browser.contexts())
    for (const tab of ctx.pages())
      console.log((await tab.locator("body").innerText()).slice(0, 800));
  console.log(errors);
  throw error;
} finally {
  await browser.close();
}
