import { createRequire } from "node:module";
import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import {
  existsSync,
  mkdtempSync,
  readFileSync,
  writeFileSync,
  renameSync,
} from "node:fs";
import { mkdirSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import {
  origin,
  api,
  until,
  publish,
  testSpec,
  fakeGroup,
  runtime,
  results,
} from "./platform-api.mjs";
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname))
  throw Error("Только локальный стенд");
const role = process.argv[2] || "all";
const roles = ["teacher", "phone", "tablet"];
assert(role === "all" || roles.includes(role));
const dir =
  process.env.CLASSROOM_DIR ||
  (role === "all" ? mkdtempSync(join(tmpdir(), "tyma-class-")) : null);
assert(
  dir && existsSync(dir),
  "Create a fresh private CLASSROOM_DIR shared by the three processes",
);
function signal(name, value = true) {
  const file = join(dir, name);
  writeFileSync(file + ".tmp", JSON.stringify(value), {
    mode: 0o600,
    flag: "wx",
  });
  renameSync(file + ".tmp", file);
}
function receive(name) {
  const file = join(dir, name);
  return until(
    name,
    async () => existsSync(file) && JSON.parse(readFileSync(file, "utf8")),
    180000,
  );
}
const browser = await firefox.launch();
const button = (p, name) => p.getByRole("button", { name, exact: true });
const errors = [];
async function tab(id, group, invitation) {
  const teacher = id === "teacher";
  const [width, height, firstName, lastName] = {
    teacher: [1400, 850, "Ирина", "Лапина"],
    phone: [390, 844, "Иван", "Орлов"],
    tablet: [820, 1024, "Мария", "Новикова"],
  }[id];
  const page = await browser.newPage({
    viewport: { width, height },
    hasTouch: !teacher,
    locale: "ru-RU",
  });
  page.setDefaultTimeout(20000);
  page.on("dialog", async (dialog) => {
    errors.push(dialog.type());
    await dialog.dismiss();
  });
  page.on("pageerror", (e) => errors.push(e.message));
  await page.goto(
    invitation
      ? origin + "/login?" + new URLSearchParams(invitation)
      : origin + "/login?register=" + (teacher ? "teacher" : "student"),
  );
  if (invitation) await button(page, "Зарегистрироваться").tap();
  const fill = (name, value) => page.locator("[name=" + name + "]").fill(value);
  await fill("login", "class_" + randomUUID().slice(-9));
  await fill("password", randomUUID());
  await button(page, "Продолжить").click();
  await fill("lastName", lastName);
  await fill("firstName", firstName);
  await fill("middleName", "Алексеев" + (id === "phone" ? "ич" : "на"));
  if (teacher)
    await fill(
      "teacherSecretCode",
      process.env.TEACHER_CODE ?? "tthack-teacher-local",
    );
  else await fill("groupId", group);
  await button(page, "Зарегистрироваться").click();
  await page.waitForURL(teacher ? /\/sessions/ : /\/assignments/);
  signal(id + "-ready");
  return page;
}
const shot = async (page, label) => {
  await page.evaluate(() => document.fonts.ready);
  assert(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  );
  if (process.env.CHECK_SCREENSHOTS) {
    mkdirSync(process.env.CHECK_SCREENSHOTS, { recursive: true });
    await page.screenshot({
      path: join(process.env.CHECK_SCREENSHOTS, "classroom-" + label + ".png"),
    });
  }
};
async function teach() {
  const group = fakeGroup();
  signal("group", group);
  const t = await tab("teacher", group);
  const { token } = await t.evaluate(() =>
    JSON.parse(sessionStorage.getItem("tthack.identity")),
  );
  const spec = testSpec("SharedAndControlled", "закономерности", {
    questions: 3,
  });
  spec.name = "Алгоритмы и поиск";
  for (const [i, s] of [
    "Стек работает по принципу LIFO.",
    "Двоичный поиск требует упорядоченных данных.",
    "Очередь работает по принципу FIFO.",
  ].entries())
    spec.questions[i].content = s;

  const { testId } = await publish(token, spec);
  const waitBoth = (label) =>
    Promise.all(["phone", "tablet"].map((id) => receive(id + "-" + label)));
  // The phone registers through the invitation after the teacher starts.
  await receive("tablet-ready");
  const { sessionId } = await api("sessions/sessions", {
    token,
    method: "POST",
    body: {
      name: "Алгоритмы · Практика",
      testId,
      groupIds: [group],
      studentIds: [],
      maxAttempts: 1,
      monitoringEnabled: true,
      obfuscationEnabled: true,
      blockSuspiciousActions: true,
      start: { mode: "Manual" },
      end: { mode: "Manual" },
    },
  });
  await t.goto(origin + "/sessions/" + sessionId);
  await button(t, "Подготовить сессию").click();
  await button(t, "Запустить прохождение").click();
  await button(t, "Открыть первый вопрос").waitFor();
  signal("room", {
    code: (await runtime(token, sessionId)).run.joinCode,
    sessionId,
  });
  await waitBoth("joined");
  for (let n = 0; n < 3; n++) {
    await button(t, n ? "Следующий вопрос" : "Открыть первый вопрос").click();
    await waitBoth("ack" + n);
  }
  await t
    .getByRole("status")
    .filter({ hasText: /Ответили\s*2/ })
    .waitFor();
  await shot(t, "teacher");
  await button(t, "Завершить сессию").click();
  await button(t.getByRole("dialog"), "Завершить сессию").click();
  const final = await until("итог", async () => {
    const r = await results(token, sessionId);
    return r.finalized && r;
  });
  const timeline = await api(
    "test-taking/sessions/" + sessionId + "/timeline",
    { token },
  );
  assert.equal(timeline.filter((s) => s.kind === "Submitted").length, 2);
  assert.equal(timeline.filter((s) => s.kind === "Answered").length, 6);
  assert.equal(final.participants.length, 2);
  signal("final");
  console.log("2 students × 3, 6 receipts, 2 submissions, finalized");
}
async function study(id) {
  const group = await receive("group");
  const invitation = id === "phone" ? await receive("room") : undefined;
  const p = await tab(id, group, invitation);
  const { sessionId, code } = invitation ?? (await receive("room"));
  if (invitation) assert.equal(await p.locator("#session-code").inputValue(), code);
  else await p.locator("#session-code").fill(code);
  await button(p, "Подключиться").tap();
  await p.waitForURL("**/sessions/" + sessionId + "**");
  signal(id + "-joined");
  const phone = id === "phone";
  for (let n = 0; n < 3; n++) {
    if (n === 1 && !phone) {
      await receive("second");
      await p.context().setOffline(false);
      await p.evaluate(() => window.dispatchEvent(new Event("online")));
    }
    const region = p.getByRole("region", {
      name: "Вопрос " + (n + 1),
      exact: true,
    });
    await region.waitFor();
    if (n === 1 && phone) {
      signal("second");
      await p.setViewportSize({ width: 844, height: 390 });
    }
    if (n === 2 && phone) await p.setViewportSize({ width: 390, height: 844 });
    await region
      .getByRole("radio", {
        name: !phone && n === 2 ? "Неверно" : "Верно",
        exact: true,
      })
      .tap();
    const ack = p.waitForResponse(
      (r) => r.request().method() === "PUT" && r.url().includes("/answers/"),
    );
    await button(p, "Сохранить ответ").tap();
    assert.equal((await ack).status(), 200);
    if (n === 1) await shot(p, phone ? "landscape" : "tablet");
    if (n === 0 && !phone) await p.context().setOffline(true);
    signal(id + "-ack" + n);
  }
  await receive("final");
  await p.locator(".student-question").waitFor({ state: "hidden" });
  await shot(p, phone ? "submitted" : "tablet-submitted");
  console.log(id, "3 receipts, session finished");
}
try {
  await Promise.all(
    (role === "all" ? roles : [role]).map((id) =>
      id === "teacher" ? teach() : study(id),
    ),
  );
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
