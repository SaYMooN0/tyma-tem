import { createRequire } from "node:module";
import { randomUUID } from "node:crypto";
import { setTimeout as wait } from "node:timers/promises";
import assert from "node:assert/strict";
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
if (dir)
  await (await import("node:fs/promises")).mkdir(dir, { recursive: true });
const browser = await firefox.launch();
try {
  const group = fakeGroup();
  const teacher = await register("Teacher", "jour");
  const learners = await Promise.all(
    ["Соколов", "Воронов", "Петров", "Комаров"].map((lastName, i) =>
      register("Student", "jr" + i, group, {
        lastName,
        firstName: ["Олег", "Павел", "Кирилл", "Иван"][i],
      }),
    ),
  );
  const spec = testSpec("FreeNavigation", "журнал", { questions: 36 });
  spec.settings.questionOrder = "Random";
  spec.questions[11].content = "Что будет результатом целочисленного деления?";
  const { testId } = await publish(teacher.token, spec);
  const { sessionId } = await schedule(
    teacher.token,
    testId,
    group,
    "Основы программирования",
  );
  await command(teacher.token, sessionId, "start");
  await until(
    "открытие",
    async () => (await runtime(learners[0].token, sessionId)).canStart,
  );
  const page = await browser.newPage({
    locale: "ru-RU",
    hasTouch: true,
    viewport: { width: 1440, height: 940 },
  });
  page.on("pageerror", (err) => {
    console.error(err.message.slice(0, 200));
    process.exitCode = 1;
  });
  page.on("dialog", async (d) => {
    console.error("Unexpected native dialog");
    await d.dismiss();
    process.exitCode = 1;
  });
  page.setDefaultTimeout(11000);
  await page.addInitScript(
    (identity) =>
      sessionStorage.setItem("tthack.identity", JSON.stringify(identity)),
    teacher,
  );
  const path = "/sessions/" + sessionId + "/journal";
  const after = origin;
  const capture = async (name, sizes = [1440, 390]) => {
    for (const width of sizes) {
      await page.setViewportSize({
        width,
        height: width === 1440 ? 940 : width === 820 ? 1090 : 844,
      });
      await wait(250);
      if (dir)
        await page.screenshot({
          path: dir + "/" + name + "-" + width + ".png",
        });
    }
  };
  {
    await page.goto(after + path);
    await page.getByText("Сигналов браузера пока нет.").waitFor();
    await capture("journal-empty", [1440, 390]);
  }
  const attempts = await Promise.all(
    learners.map((student) => start(student.token, sessionId)),
  );
  let total = 0;
  const pageInstanceId = randomUUID();
  const emit = async (k, n, offset = 0) => {
    const a = attempts[k];
    const events = Array.from({ length: n }, (_, i) => ({
      eventId: randomUUID(),
      pageInstanceId,
      sequence: offset + i + 1,
      occurredAt: a.startedAt,
      questionId:
        spec.questions[i % 3 === 0 ? 11 : (i * 5 + k) % 36].questionId,
      signal: [
        { type: "text_copied", region: "test", characterCount: 10 },
        { type: "window_blurred", focused: false },
        { type: "text_selected", region: "test", characterCount: 4 },
        { type: "page_reloaded", navigationType: "reload" },
        { type: "text_pasted", region: "test", characterCount: 3, text: "123" },
      ][i % 5],
    }));
    const result = await api(
      "monitoring/attempts/" + a.attemptId + "/monitoring-events",
      { method: "POST", token: a.monitoringToken, body: { events } },
    );
    assert.equal(result.acknowledgedEventIds.length, n);
    total += n;
  };
  for (let i = 0; i < 12; i++)
    await Promise.all(attempts.map((_, k) => emit(k, 50, 50 * i)));
  console.log("seed", total, sessionId);
  console.log("Firefox", browser.version(), after);
  await page.goto(after + path);
  await page.getByRole("button", { name: "Рейтинг", exact: true }).waitFor();
  await page
    .getByText("Соколов", { exact: false })
    .first()
    .waitFor({ state: "attached" });
  await capture("journal-bars", [1440, 820, 390]);
  assert.equal(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
    true,
  );
  assert.equal(
    await page
      .locator(".plot [aria-pressed=true]")
      .innerText()
      .then((s) => s.includes("864")),
    true,
  );
  await page.locator(".plot [aria-pressed=true]").focus();
  await page.keyboard.press("ArrowRight");
  await page
    .getByRole("heading", { name: "Вопрос №13", exact: true })
    .waitFor();
  await page.keyboard.press("End");
  await page
    .getByRole("heading", { name: "Вопрос №36", exact: true })
    .waitFor();
  await page.getByRole("button", { name: /^Пик/ }).tap();
  await page
    .getByRole("heading", { name: "Вопрос №12", exact: true })
    .waitFor();
  await page.getByRole("button", { name: "Рейтинг", exact: true }).tap();
  await page.evaluate(() => window.scrollTo(0, 0));
  await capture("journal-rank");
  await page.getByRole("button", { name: "Столбцы", exact: true }).tap();
  await page.getByRole("button", { name: /Копирование/ }).tap();
  const dialog = page.getByRole("dialog");
  await dialog.getByText("Событий · 192", { exact: true }).waitFor();
  await dialog.getByLabel("Тип события").selectOption("text_pasted");
  await dialog.getByLabel("Поиск по журналу").fill("Несуществующее");
  await dialog.getByText("Событий · 0", { exact: true }).waitFor();
  await dialog.getByLabel("Поиск по журналу").fill("123");
  await dialog.getByText("Совпадений нет").waitFor({ state: "hidden" });
  await dialog.getByRole("button", { name: "Закрыть" }).tap();
  await dialog.waitFor({ state: "hidden" });
  await page.locator(".details .list").last().getByRole("button").first().tap();
  await dialog.getByText(/Событий · (216|228)/).waitFor();
  await dialog.getByRole("button", { name: "Закрыть" }).tap();
  await page.getByRole("button", { name: /Сигналы вопроса/ }).tap();
  const dlg = page.getByRole("dialog");
  await dlg.getByText(/Событий · /).waitFor();
  await capture("journal-log");
  await dlg.getByRole("button", { name: "Далее", exact: true }).tap();
  await dlg.getByText(/Страница 2 из/).waitFor();
  const item = dlg.locator("ol li summary").nth(4);
  await item.tap();
  await item.focus();
  const anchor = await item.evaluate(
    (n) => n.closest("li").querySelector("a").id,
  );
  const before = (await item.boundingBox()).y;
  await emit(0, 5, 600);
  await page.evaluate(() => window.dispatchEvent(new Event("online")));
  await dlg.getByRole("button", { name: /Обновить/ }).waitFor();
  assert.equal((await item.boundingBox()).y, before);
  assert.equal(await item.evaluate((n) => n === document.activeElement), true);
  await dlg.getByRole("button", { name: /Обновить/ }).tap();
  await dlg.getByText("Новых событий нет").waitFor();
  const refreshed = dlg.locator("#" + anchor);
  assert.equal(
    await refreshed.evaluate(
      (n) => n.closest("li").querySelector("details").open,
    ),
    true,
  );
  await refreshed.tap();
  await page.getByRole("link", { name: "Все участники" }).waitFor();
  if (await dlg.isVisible()) await page.keyboard.press("Escape");
  await page.getByRole("link", { name: "Все участники" }).tap();
  await dlg.getByText(/Страница 2 из/).waitFor();
  await page.waitForFunction(() =>
    document.activeElement?.classList.contains("student"),
  );
  await page.reload();
  await dlg.getByText(/Страница 2 из/).waitFor();
  await page.keyboard.press("Escape");
  await dlg.waitFor({ state: "hidden" });
  await page.getByLabel("Группа", { exact: true }).selectOption(group);
  await page.locator(".scope summary").tap();
  await page.locator(".scope input[type=checkbox]").first().check();
  await page.locator(".scope summary").tap();
  await page.getByText("Студентов с сигналами 1", { exact: true }).waitFor();
  await page.getByRole("button", { name: /Ход теста/ }).tap();
  await dlg.getByText("Событий · 1", { exact: true }).waitFor();
  console.log("Firefox journal passed");
} finally {
  await browser.close();
}
