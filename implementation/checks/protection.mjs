import { createRequire } from "node:module";
import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { mkdir } from "node:fs/promises";
import {
  origin,
  api,
  register,
  until,
  publish,
  testSpec,
  fakeGroup,
  runtime,
  command,
} from "./platform-api.mjs";
if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname))
  throw Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
const browser = await firefox.launch();
const width = Number(process.argv[2] || 1440);
const p = await browser.newPage({
  viewport: { width, height: width > 500 ? 900 : 844 },
  hasTouch: width < 1000,
});
const out = process.env.CHECK_SCREENSHOTS;
if (out) await mkdir(out, { recursive: true });
const login = "student_" + randomUUID().slice(0, 8),
  password = randomUUID(),
  group = fakeGroup();
const { token } = await register("Teacher", "t");
const student = await register("Student", "s", group, { login, password });
const errors = [];
p.setDefaultTimeout(11000);
p.on("pageerror", (e) => errors.push(e.message));
p.on("dialog", async (dialog) => {
  errors.push("Unexpected browser dialog " + dialog.type());
  await dialog.dismiss();
});
const button = (name, root = p) =>
  root.getByRole("button", { name, exact: true });
const blocked = () =>
  p.evaluate(() => {
    const events = ["copy", "paste", "cut", "contextmenu"].map(
      (type) => new Event(type, { cancelable: true, bubbles: true }),
    );
    for (const code of ["F12", "PrintScreen"])
      events.push(
        new KeyboardEvent("keydown", { code, cancelable: true, bubbles: true }),
      );
    return events.map((event) => !document.body.dispatchEvent(event));
  });
try {
  await p.goto(origin + "/login");
  await p.locator("[name=login]").fill(login);
  await p.locator("[name=password]").fill(password);
  await button("Войти").click();
  await p.waitForURL(/assignments/);
  for (const enabled of [false, true]) {
    const spec = testSpec("OnlyForward", "защита", { manual: true });
    spec.questions[0].content =
      "Двоичный поиск работает на отсортированном массиве.";
    const { testId } = await publish(token, spec);
    const { sessionId } = await api("sessions/sessions", {
      token,
      method: "POST",
      body: {
        name: "Поиск в массиве",
        testId,
        groupIds: [group],
        studentIds: [],
        maxAttempts: 1,
        monitoringEnabled: true,
        obfuscationEnabled: enabled,
        blockSuspiciousActions: enabled,
        start: { mode: "Manual" },
        end: { mode: "Manual" },
      },
    });
    await command(token, sessionId, "start");
    await until(
      "допуск",
      async () => (await runtime(student.token, sessionId)).canStart,
    );
    await p.goto(origin + "/sessions/" + sessionId);
    await button("Начать тест").click();
    const choice = p.getByRole("radio", { name: "Верно", exact: true });
    await choice.waitFor({ timeout: 5500 });
    const capture = await p.evaluate(() =>
      [...document.querySelectorAll(".condition, .choices .option")]
        .map((e) => e.textContent.trim())
        .filter(Boolean),
    );
    assert.equal(capture.length, enabled ? 0 : 3);
    assert.deepEqual(await blocked(), Array(6).fill(enabled));
    await p.evaluate(() => document.fonts.ready);
    if (out)
      await p
        .locator(".student-question")
        .screenshot({
          path: out + "/protection-" + width + "-" + enabled + ".png",
        });
    await choice.check();
    await choice.focus();
    if (enabled)
      await p.waitForFunction(
        () =>
          document.querySelector(".condition .rendered-text :is(span,bdi)[id]") &&
          document.querySelector(".student-question .option span > :is(span,bdi)[id]"),
        undefined,
        { timeout: 3500 },
      );
    const samples = await p.locator(".condition").evaluate(async (node) => {
      const answers = document.querySelector(".student-question fieldset");
      const records = [];
      const read = () => {
        const tag = node.querySelector(
          ".rendered-text :is(span,bdi)[id]",
        );
        const bounds = node.getBoundingClientRect();
        const option = answers.querySelector(".option span > :is(span,bdi)[id]");
        records.push({
          answerId: answers.id,
          optionTag: option?.tagName,
          optionId: option?.id,
          hiddenAnswers: answers.querySelectorAll("[hidden][aria-hidden=true]")
            .length,
          id: node.id,
          tag: tag?.tagName,
          shell: tag?.id,
          invisible: node.querySelectorAll("[hidden][aria-hidden=true]").length,
          width: bounds.width,
          height: bounds.height,
          at: performance.now(),
        });
      };
      read();
      const observer = new MutationObserver(read);
      observer.observe(node, { attributeFilter: ["id"] });
      await new Promise((resolve) => setTimeout(resolve, 2150));
      observer.disconnect();
      return records;
    });
    if (enabled) {
      assert.ok(samples.length >= 3);
      assert.ok(
        samples.every(
          (s) =>
            s.optionId &&
            s.answerId &&
            s.hiddenAnswers > 0 &&
            s.hiddenAnswers <= 3,
        ),
      );
      assert.ok(new Set(samples.map((s) => s.answerId)).size >= 3);
      assert.ok(new Set(samples.map((s) => s.optionTag)).size === 2);
      assert.ok(new Set(samples.map((s) => s.optionId)).size >= 3);
      assert.equal(new Set(samples.map((s) => s.id)).size, samples.length);
      for (let i = 1; i < samples.length; i++) {
        const prev = samples[i - 1],
          cur = samples[i];
        assert.notEqual(cur.tag, prev.tag);
        assert.notEqual(cur.shell, prev.shell);
        assert.notEqual(cur.invisible, prev.invisible);
        assert.ok(cur.invisible <= 3 && cur.invisible > 0);
        assert.equal(cur.width, prev.width);
        assert.equal(cur.height, prev.height);
      }
    } else {
      assert.equal(samples.length, 1);
      assert.equal(samples[0].hiddenAnswers, 0);
    }
    assert.ok(await choice.isChecked());
    assert.ok(await choice.evaluate((e) => document.activeElement === e));
    console.log(
      "DOM",
      width,
      enabled,
      samples.map((s, i) => [
        s.tag,
        s.invisible,
        i ? Math.round(s.at - samples[i - 1].at) : 0,
      ]),
    );
    const before = performance.now();
    await button("Далее").click();
    const field = p.getByRole("textbox", { name: /Ваш ответ/ });
    await field.fill("Логарифмическая сложность");
    console.log({
      enabled,
      throughInputMs: Math.round(performance.now() - before),
    });
    const answerId = await field.evaluate((e) => {
      e.setSelectionRange(3, 3);
      return e.closest("fieldset").id;
    });
    await p.waitForTimeout(1100);
    assert.equal(await field.evaluate((e) => e.selectionStart), 3);
    assert.equal(
      (await field.evaluate((e) => e.closest("fieldset").id)) !== answerId,
      enabled,
    );
    assert.equal(await field.inputValue(), "Логарифмическая сложность");
    assert.ok(await field.evaluate((e) => document.activeElement === e));
    await button("Сдать работу").click();
    await button("Сдать работу", p.getByRole("dialog")).click();
    await field.waitFor({ state: "hidden" });
    await until(
      "подтверждение",
      async () => !(await runtime(student.token, sessionId)).activeAttemptId,
    );
    assert.deepEqual(await blocked(), Array(6).fill(false));
    const timeline = await api(
      "test-taking/sessions/" + sessionId + "/timeline",
      { token },
    );
    assert.equal(timeline.filter((e) => e.kind === "Answered").length, 2);
    const attempt = timeline[0].attemptId;
    const grade = await until("оценка", () =>
      api("grading/attempts/" + attempt + "/grading", { token }),
    );
    assert.equal(
      grade.questions[0].studentAnswer,
      spec.questions[0].expectedAnswer,
    );
    assert.equal(grade.questions[1].studentAnswer, "Логарифмическая сложность");
    console.log(
      "saved",
      timeline.map((e) => e.kind),
    );
    await command(token, sessionId, "finish");
  }
  assert.deepEqual(errors, []);
} catch (e) {
  console.log(
    errors,
    p.url(),
    (await p.locator("body").innerText()).slice(-800),
  );
  throw e;
} finally {
  await browser.close();
}
