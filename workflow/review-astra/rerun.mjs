import { createRequire } from "node:module";

import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";

import {
  command,
  fakeGroup,
  api,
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
} from "../../implementation/checks/platform-api.mjs";

if (!["localhost","127.0.0.1"].includes(new URL(origin).hostname))
  throw new Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(
  process.env.PLAYWRIGHT_PATH || "playwright",
);
const browser = await firefox.launch();
try {
  const group = fakeGroup(),
    login = "teacher_" + randomUUID().slice(0, 8),
    password = randomUUID();
  const { token } = await register("Teacher", "exam", undefined, {
    login,
    password,
  });
  const users = [];
  for (let i = 0; i < 20; i++)
    users.push(
      await register("Student", "learner" + i, group, {
        lastName: i ? "Тестов" : "Иванов",
      }),
    );
  const spec = testSpec("FreeNavigation", "журнал", { manual: true });
  const { testId } = await publish(token, spec);
  const { sessionId } = await schedule(token, testId, group, "Семинар");
  await command(token, sessionId, "start");
  await until(
    "ready",
    async () => (await runtime(users[0].token, sessionId)).canStart,
  );
  async function send(a, n) {
    const events = Array.from({ length: n }, (_, i) => ({
      eventId: randomUUID(),
      pageInstanceId: a.page,
      sequence: ++a.seq,
      occurredAt: new Date(
        Date.parse(a.startedAt) + Math.max(1, Date.now() - a.t - 40),
      ).toISOString(),
      questionId: spec.questions[0].questionId,
      signal: { type: "text_selected", region: "test", characterCount: 6 },
    }));
    const ack = await api(
      "monitoring/attempts/" + a.attemptId + "/monitoring-events",
      { method: "POST", token: a.monitoringToken, body: { events } },
    );
    assert.equal(ack.acknowledgedEventIds.length, n);
  }
  const attempts = [];
  for (const u of users) {
    const a = await start(u.token, sessionId);
    a.t = Date.now();
    a.seq = 0;
    a.page = randomUUID();
    attempts.push(a);
    await save(
      u.token,
      a.attemptId,
      spec.questions[0].questionId,
      spec.questions[0].choices[0].id,
    );
    await save(u.token, a.attemptId, spec.questions[1].questionId, "Решение");
    await new Promise((r) => setTimeout(r, 60));
    await send(a, 55);
    if (u !== users[19]) await submit(u.token, a.attemptId);
  }
  const url = origin + "/sessions/" + sessionId;
  async function open() {
    const p = await browser.newPage({
      viewport: { width: 390, height: 844 },
      hasTouch: true,
      locale: "ru-RU",
    });
    await p.route("**/*", (r) =>
      new URL(r.request().url()).origin === origin ? r.continue() : r.abort(),
    );
    p.setDefaultTimeout(10000);
    await p.goto(origin + "/login");
    await p.locator("[name=login]").fill(login);
    await p.locator("[name=password]").fill(password);
    await p.getByRole("button", { name: "Войти", exact: true }).click();
    await p.waitForURL(/sessions/);
    return p;
  }
  const p = await open(),
    o = await open();
  const work = url + "/results?attempt=" + attempts[0].attemptId;
  const field = (t) => t.getByRole("spinbutton").last();
  const btn = (t, name) => t.getByRole("button", { name, exact: true });
  for (const t of [p, o]) {
    await t.goto(work);
    await field(t).waitFor();
  }
  await field(o).fill("0");
  await field(p).fill("1");
  await btn(p, "Сохранить баллы").click();
  await p.getByText("Баллы сохранены", { exact: true }).waitFor();
  if (await btn(o, "Сохранить баллы").isVisible()) {
    const res = o.waitForResponse((r) => r.url().endsWith("/grades"));
    await btn(o, "Сохранить баллы").click();
    console.log("PUT status", (await res).status());
  }
  await o.getByText(/На сервере 1 .*У вас 0/).waitFor();
  assert.equal(await field(o).inputValue(), "0");
  await btn(o, "Принять с сервера").click();
  assert.equal(await field(o).inputValue(), "1");
  await field(o).fill("0");
  await field(p).fill("0.5");
  await btn(p, "Сохранить баллы").click();
  await p.getByText("Баллы сохранены", { exact: true }).waitFor();
  await o.evaluate(() => window.dispatchEvent(new Event("online")));
  await btn(o, "Оставить мои баллы").click();
  await btn(o, "Сохранить баллы").click();
  await o.getByText("Баллы сохранены", { exact: true }).waitFor();
  await p.evaluate(() => window.dispatchEvent(new Event("focus")));
  await p.waitForTimeout(900);
  console.log("clean readback", await field(p).inputValue());
  let phase = "initial";
  p.on("response", async (r) => {
    const u = new URL(r.url());
    if (!/\/(timeline|monitoring-events)$/.test(u.pathname)) return;
    try {
      const b = await r.body(),
        j = JSON.parse(b);
      console.log(
        phase,
        u.pathname.split("/").pop(),
        u.searchParams.get("known"),
        j.delta,
        (j.items ?? j.events)?.length,
        b.length,
      );
    } catch {}
  });
  const count = (n) => p.getByText("Событий · " + n, { exact: true }).waitFor();
  let now = Date.now();
  await p.goto(url + "/journal");
  await count(1179);
  console.log("load ms", Date.now() - now);
  phase = "idle";
  await p.waitForTimeout(9600);
  phase = "delta";
  await send(attempts[19], 3);
  await save(
    users[19].token,
    attempts[19].attemptId,
    spec.questions[1].questionId,
    "Другое решение",
  );
  await count(1183);
  const search = p.getByLabel("Поиск по журналу");
  phase = "search";
  now = Date.now();
  await search.fill("Иванов");
  await count(59);
  console.log("filter ms", Date.now() - now);
  await p.waitForTimeout(1400);
  phase = "clear";
  await search.fill("");
  await count(1183);
  await p.waitForTimeout(1400);
  phase = "group";
  await p.getByLabel("Группа", { exact: true }).selectOption(group);
  await p.waitForTimeout(1400);
  phase = "next";
  await btn(p, "Далее").click();
  await p.getByText("Страница 2 из 30").waitFor();
  await p.waitForTimeout(1400);
  const link = p.locator("ol a.student").nth(8);
  const id = await link.getAttribute("id");
  assert(id);
  phase = "detail";
  await link.click();
  await p.getByRole("link", { name: "Все участники" }).waitFor();
  await p.waitForTimeout(1000);
  await send(attempts[19], 40);
  phase = "return";
  await p.getByRole("link", { name: "Все участники" }).click();
  await count(1223);
  await p.waitForTimeout(700);
  console.log(
    "page",
    await p.getByRole("navigation", { name: "Страницы журнала" }).textContent(),
    "same focus",
    id === (await p.evaluate(() => document.activeElement.id)),
  );
  phase = "event";
  await p.getByText("Все события", { exact: true }).first().click();
  await p.getByRole("button", { name: /Ответ изменён/ }).click();
  await count(1);
  console.log("event filter ok");
  await p.waitForTimeout(1300);
  await submit(users[19].token, attempts[19].attemptId);
} finally {
  await browser.close();
}
