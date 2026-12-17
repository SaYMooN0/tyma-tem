import { createRequire } from "node:module";
import { randomUUID } from "node:crypto";
import assert from "node:assert/strict";
const { firefox } = createRequire(import.meta.url)(process.env.PLAYWRIGHT_PATH || "playwright");
const site = "https://tthack.gray-advantage.ru";
const browser = await firefox.launch();
try {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, hasTouch: true });
  const errors = [];
  page.on("pageerror", (e) => errors.push(e.message));
  // Registration validation must never submit a new identity on the public site.
  await page.route("**/api/**", (route) => {
    const req = route.request();
    if (new URL(req.url()).pathname === "/api/identity-service/check-login") return route.continue();
    errors.push(new URL(req.url()).pathname);
    return route.abort();
  });
  await page.goto(site + "/");
  await page.waitForURL(/\/login/);
  await page.getByRole("button", { name: "Зарегистрироваться", exact: true }).tap();
  await page.locator("[name=login]").fill("smoke_" + randomUUID().slice(-10));
  await page.locator("[name=password]").fill("1234");
  const next = page.getByRole("button", { name: "Продолжить", exact: true });
  await next.tap();
  await page.getByText(/Укажите пароль длиной/).waitFor();
  await page.locator("[name=password]").fill(randomUUID());
  await next.tap();
  await page.locator("[name=groupId]").waitFor();
  await page.getByText("Я преподаватель", { exact: true }).tap();
  await page.locator("[name=teacherSecretCode]").waitFor();
  await page.getByRole("button", { name: "Зарегистрироваться", exact: true }).tap();
  await page.getByText("Введите секретный код", { exact: true }).waitFor();
  for (const [width, height] of [
    [390, 844],
    [844, 390],
    [1440, 900]
  ]) {
    await page.setViewportSize({ width, height });
    assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  }
  assert.deepEqual(errors, []);
  console.log("Firefox", browser.version(), "registration and role validation passed");
  const health = [
    "identity-service",
    "tests-creation",
    "tests-storage",
    "sessions",
    "test-taking",
    "monitoring",
    "grading",
    "results"
  ];
  for (const service of health) {
    const result = await page.request.get(site + "/api/" + service + "/health/ready");
    assert.equal(result.status(), 200, service);
  }
  console.log("HTTPS ready", health.length);
} finally {
  await browser.close();
}
