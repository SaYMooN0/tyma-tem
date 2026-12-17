import { createRequire } from "node:module";
import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { fileURLToPath } from "node:url";
import {
  origin,
  api,
  register,
  until,
  publish,
  testSpec,
  fakeGroup,
  runtime,
  command
} from "../implementation/checks/platform-api.mjs";
if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname)) throw Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(process.env.PLAYWRIGHT_PATH || "playwright");
const browser = await firefox.launch();
const width = Number(process.argv[2] || 1440);
const p = await browser.newPage({ viewport: { width, height: width > 500 ? 900 : 844 }, hasTouch: width < 1000 });
const out = fileURLToPath(new URL("./screenshots/", import.meta.url));
const login = "student_" + randomUUID().slice(0, 8),
  password = randomUUID(),
  group = fakeGroup();
const { token } = await register("Teacher", "t");
const student = await register("Student", "s", group, { login, password });
const errors = [];
p.setDefaultTimeout(11000);
p.on("pageerror", (e) => errors.push(e.message));
const button = (name, root = p) => root.getByRole("button", { name, exact: true });
const blocked = () =>
  p.evaluate(() => {
    const events = ["copy", "paste", "cut", "contextmenu"].map(
      (type) => new Event(type, { cancelable: true, bubbles: true })
    );
    for (const code of ["F12", "PrintScreen"])
      events.push(new KeyboardEvent("keydown", { code, cancelable: true, bubbles: true }));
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
    spec.settings.blockSuspiciousActions = enabled;
    spec.questions[0].content = "Двоичный поиск работает на отсортированном массиве.";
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
        start: { mode: "Manual" },
        end: { mode: "Manual" }
      }
    });
    await command(token, sessionId, "start");
    await until("допуск", async () => (await runtime(student.token, sessionId)).canStart);
    await p.goto(origin + "/sessions/" + sessionId);
    await button("Начать тест").click();
    const choice = p.getByRole("radio", { name: "Верно", exact: true });
    await choice.waitFor({ timeout: 5500 });
    const capture = await p.evaluate(() =>
      [...document.querySelectorAll(".condition, .choices .option")].map((e) => e.textContent.trim()).filter(Boolean)
    );
    assert.equal(capture.length, enabled ? 0 : 3);
    assert.deepEqual(await blocked(), Array(6).fill(enabled));
    await p.evaluate(() => document.fonts.ready);
    await p.locator(".student-question").screenshot({ path: out + "protection-" + width + "-" + enabled + ".png" });
    const before = performance.now();
    await choice.check();
    await button("Далее").click();
    const field = p.getByRole("textbox", { name: /Ваш ответ/ });
    await field.fill("Логарифмическая сложность");
    console.log({ enabled, capture, throughInputMs: Math.round(performance.now() - before) });
    await button("Сдать работу").click();
    await button("Сдать работу", p.getByRole("dialog")).click();
    await field.waitFor({ state: "hidden" });
    await until("подтверждение", async () => !(await runtime(student.token, sessionId)).activeAttemptId);
    assert.deepEqual(await blocked(), Array(6).fill(false));
    const timeline = await api("test-taking/sessions/" + sessionId + "/timeline", { token });
    assert.equal(timeline.filter((e) => e.kind === "Answered").length, 2);
    const attempt = timeline[0].attemptId;
    const grade = await until("оценка", () => api("grading/attempts/" + attempt + "/grading", { token }));
    assert.equal(grade.questions[0].studentAnswer, spec.questions[0].expectedAnswer);
    assert.equal(grade.questions[1].studentAnswer, "Логарифмическая сложность");
    console.log(
      "saved",
      timeline.map((e) => e.kind)
    );
    await command(token, sessionId, "finish");
  }
  assert.deepEqual(errors, []);
} catch (e) {
  console.log(errors, p.url(), (await p.locator("body").innerText()).slice(-800));
  throw e;
} finally {
  await browser.close();
}
