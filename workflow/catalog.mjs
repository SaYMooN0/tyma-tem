import { createRequire } from "node:module";
import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { fileURLToPath } from "node:url";
import { origin, api, register, publish, testSpec, fakeGroup, until } from "../implementation/checks/platform-api.mjs";
assert(["localhost", "127.0.0.1"].includes(new URL(origin).hostname));
const { firefox } = createRequire(import.meta.url)(process.env.PLAYWRIGHT_PATH || "playwright");
const group = fakeGroup(),
  login = "catalog_" + randomUUID().slice(-9),
  password = randomUUID();
const { token } = await register("Teacher", "t", null, { login, password });
await register("Student", "s", group);
const test = testSpec("FreeNavigation", "каталог");
test.name = "Информатика · Поиск в массиве";
const { testId } = await publish(token, test);
const browser = await firefox.launch();
const width = Number(process.argv[2] || 390);
const page = await browser.newPage({
  viewport: { width, height: width < 600 ? 844 : 920 },
  hasTouch: true,
  locale: "ru-RU"
});
page.setDefaultTimeout(7500);
const errors = [];
page.on("pageerror", (error) => errors.push(error.message));
const button = (name, root = page) => root.getByRole("button", { name, exact: true });
const go = (path) => page.goto(origin + path);
const row = page.locator('[data-test="' + testId + '"]');
const shot = async (label) => {
  await page.evaluate(() => document.fonts.ready);
  await page.waitForFunction(() => document.documentElement.scrollWidth <= innerWidth);

  await page.screenshot({
    path: fileURLToPath(new URL("./screenshots/catalog-" + width + "-" + label + ".png", import.meta.url))
  });
};
const action = async (name) => {
  await row.getByRole("button", { name: /Действия с тестом/ }).tap();
  await page.getByText(name, { exact: true }).filter({ visible: true }).last().tap();
};
try {
  await go("/login");
  await page.locator("[name=login]").fill(login);
  await page.locator("[name=password]").fill(password);
  await button("Войти").tap();
  await page.waitForURL(/\/sessions/);
  await go("/archive");
  await page.getByText("Архив пуст").waitFor();
  await go("/catalog");
  await row.waitFor();
  await action("Копировать в черновики");
  await page.waitForURL(/\/drafts\/[0-9a-f-]{36}/);
  await go("/tests");
  await action("Архивировать");
  await button("Архивировать", page.getByRole("dialog")).tap();
  await row.waitFor({ state: "hidden" });
  await go("/archive");
  await row.waitFor();
  await shot("archive");
  await action("Восстановить");
  await row.waitFor({ state: "hidden" });
  await go("/tests");
  await action("Назначить сессию");
  await page.waitForURL(/\/sessions\/new/);
  await page.getByPlaceholder("Поиск по номеру группы").fill(group);
  await page.locator("label.choice.group").filter({ hasText: group }).tap();
  await button("Показать состав группы " + group).waitFor();
  await page.locator("#session-name").fill("Практикум по поиску");
  await shot("assignment");
  await button("Назначить тест").tap();
  await page.waitForURL(/\/sessions\/[0-9a-f-]{36}/);
  const path = new URL(page.url()).pathname;
  const read = () => api("sessions" + path, { token });
  assert.equal((await read()).name, "Практикум по поиску");
  await go(path + "/edit");
  await page.locator("#session-name").fill("Поиск в упорядоченном массиве");
  await button("Сохранить изменения").tap();
  await page.waitForURL((u) => u.pathname === path);
  assert.equal((await read()).name, "Поиск в упорядоченном массиве");
  await button("Отменить сессию").tap();
  await button("Отменить сессию", page.getByRole("dialog")).tap();
  await until("отмена", async () => (await read()).status === "Cancelled");
  assert.deepEqual(errors, []);
  console.log(width, "catalog copied, archived, restored, assigned to group, edited and cancelled");
} catch (e) {
  console.log(page.url(), (await page.locator("body").innerText()).slice(-450), errors);
  throw e;
} finally {
  await browser.close();
}
