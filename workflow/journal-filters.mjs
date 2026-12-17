import { createRequire } from "node:module";
import { randomUUID } from "node:crypto";
import assert from "node:assert/strict";
import {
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
} from "../implementation/checks/platform-api.mjs";

if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname))
  throw new Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
const group = fakeGroup();
const teacher = await register("Teacher", "journal");
const student = await register("Student", "journal", group);
const spec = testSpec("FreeNavigation", "фильтры");
const { testId } = await publish(teacher.token, spec);
const { sessionId } = await schedule(teacher.token, testId, group, "Журнал");
await command(teacher.token, sessionId, "start");
await until(
  "открытие",
  async () => (await runtime(student.token, sessionId)).canStart,
);
const attempt = await start(student.token, sessionId);
const pageInstanceId = randomUUID();
const events = Array.from({ length: 50 }, (_, i) => ({
  eventId: randomUUID(),
  pageInstanceId,
  sequence: i + 1,
  occurredAt: attempt.startedAt,
  questionId: spec.questions[0].questionId,
  signal: { type: "text_selected", region: "test", characterCount: 6 },
}));
const ack = await api(
  "monitoring/attempts/" + attempt.attemptId + "/monitoring-events",
  {
    method: "POST",
    token: attempt.monitoringToken,
    body: { events },
  },
);
assert.equal(ack.acknowledgedEventIds.length, events.length);
await submit(student.token, attempt.attemptId);

const browser = await firefox.launch();
try {
  const page = await browser.newPage({
    viewport: { width: 390, height: 844 },
    hasTouch: true,
    locale: "ru-RU",
  });
  page.setDefaultTimeout(10000);
  await page.addInitScript(
    (identity) =>
      sessionStorage.setItem("tthack.identity", JSON.stringify(identity)),
    teacher,
  );
  const reads = [];
  const count = (n) =>
    page.getByText("Событий · " + n, { exact: true }).waitFor();
  const search = page.getByLabel("Поиск по журналу");
  const groups = page.getByLabel("Группа", { exact: true });
  const next = page.getByRole("button", { name: "Далее", exact: true });
  const second = page.getByText("Страница 2 из 2");
  const detail = page.getByRole("link", { name: "Все участники" });
  const query = (name, value) =>
    page.waitForURL((u) => u.searchParams.get(name) === value);
  await page.goto(origin + "/sessions/" + sessionId + "/journal");
  await count(52);
  page.on("request", (r) => {
    const u = new URL(r.url());
    if (/\/(timeline|monitoring-events)$/.test(u.pathname)) reads.push(u);
  });
  await search.fill("несуществующий");
  await count(0);
  await query("search", "несуществующий");
  await search.fill("");
  await count(52);
  await query("search", null);
  await groups.selectOption(group);
  await query("group", group);
  await page.getByText("Все события", { exact: true }).first().tap();
  await page.getByRole("button", { name: /Выделение текста/ }).tap();
  await count(50);
  await query("event", "text_selected");
  await search.fill("Тестов");
  await query("search", "Тестов");
  await next.tap();
  await second.waitFor();
  await query("journalPage", "2");
  const overviewURL = page.url();
  const signalDelta = page.waitForResponse((r) =>
    r.url().includes("/monitoring-events?"),
  );
  const stepsDelta = page.waitForResponse((r) =>
    r.url().includes("/timeline?"),
  );
  await page.evaluate(() => window.dispatchEvent(new Event("online")));
  for (const response of await Promise.all([signalDelta, stepsDelta]))
    assert.equal((await response.json()).delta, true);
  for (const u of reads) {
    const expected = u.pathname.endsWith("/timeline") ? "2" : "50";
    assert.equal(
      u.searchParams.get("known"),
      expected,
      "Курсор сброшен для " + u.pathname,
    );
  }
  const link = page.locator("ol a.student").first();
  const expected = await link.getAttribute("id");
  await link.tap();
  await detail.waitFor();
  await count(52);
  await page.goBack();
  await page.waitForURL(overviewURL);
  await count(50);
  await second.waitFor();
  assert.equal(await groups.inputValue(), group);
  assert.equal(await search.inputValue(), "Тестов");
  await page.goForward();
  await detail.waitFor();
  await query("attempt", attempt.attemptId);
  await detail.tap();
  await page.waitForFunction(
    (id) => document.activeElement?.id === id,
    expected,
  );
  await second.waitFor();
  await page.reload();
  await count(50);
  await second.waitFor();
  assert.equal(await search.inputValue(), "Тестов");
  console.log(
    "Firefox",
    browser.version(),
    "· фильтры, курсоры, попытка, назад/вперёд, фокус и перезагрузка прошли",
  );
} finally {
  await browser.close();
}
