import { createRequire } from "node:module";
import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { fileURLToPath } from "node:url";
import { origin, api, register, until } from "../implementation/checks/platform-api.mjs";
import {
  examples,
  attachmentExamples,
  prompt
} from "../implementation/frontend/src/lib/components/draft/import-json.ts";
if (!["localhost", "127.0.0.1"].includes(new URL(origin).hostname)) throw Error("Только локальный стенд");
const { firefox } = createRequire(import.meta.url)(process.env.PLAYWRIGHT_PATH || "playwright");
const browser = await firefox.launch();
const width = Number(process.argv[2] || 1440);
const p = await browser.newPage({ viewport: { width, height: width > 500 ? 900 : 844 }, hasTouch: width < 1000 });
const out = fileURLToPath(new URL("./screenshots/", import.meta.url));
const login = "import_" + randomUUID().slice(0, 8),
  password = randomUUID();
const { token } = await register("Teacher", "t", undefined, { login, password });
const errors = [];
p.setDefaultTimeout(11000);
p.on("pageerror", (e) => errors.push(e.message));
const shot = async (label) => {
  await p.screenshot({ path: out + "import-" + width + "-" + label + ".png" });
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
};
const click = async (text) => p.getByText(text, { exact: true }).filter({ visible: true }).first().click();
try {
  await p.goto(origin + "/login");
  await p.locator("[name=login]").fill(login);
  await p.locator("[name=password]").fill(password);
  await click("Войти");
  await p.waitForURL(/sessions/);
  await p.goto(origin + "/drafts/new");
  await p.locator("dialog[open] input").fill("Логика и структуры данных");
  await click("Импорт JSON");
  const area = p.locator("#import-source");
  await area.waitFor();
  await click("Скопировать промпт");
  const copied = p.getByText("Промпт скопирован", { exact: true });
  await copied.or(p.locator("textarea[readonly]")).first().waitFor();
  if (!(await copied.count())) assert.equal(await p.locator("textarea[readonly]").inputValue(), prompt);
  console.log("copy", (await copied.count()) ? "clipboard" : "manual");
  const path = "tests-creation/drafts/" + new URL(p.url()).pathname.split("/")[2];
  const draft = () => api(path, { token });
  const initial = await draft();
  await area.fill('{"questions":[{"kind":"SingleChoice","choices":["A","B"],"answer":3,"blocks":["X"]}]}');
  await p.getByRole("alert").filter({ hasText: "Вопрос 1" }).waitFor();
  assert.equal((await draft()).revision, initial.revision);
  await area.fill(JSON.stringify({ questions: examples }));
  await shot("dialog");
  await click("Добавить вопросы");
  await area.waitFor({ state: "hidden" });
  const first = await draft();
  assert.equal(first.content.questions.length, 7);
  await click("Импорт JSON");
  await area.fill(JSON.stringify({ questions: attachmentExamples }));
  await click("Добавить вопросы");
  await p.getByText(/Прикрепите один файл/).waitFor();
  assert.deepEqual((await draft()).content, first.content);
  const png = Buffer.from(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=",
    "base64"
  );
  const wav = Buffer.alloc(1644);
  wav.write("RIFF");
  wav.writeUInt32LE(1636, 4);
  wav.write("WAVEfmt ", 8);
  wav.writeUInt32LE(16, 16);
  wav.writeUInt16LE(1, 20);
  wav.writeUInt16LE(1, 22);
  wav.writeUInt32LE(8000, 24);
  wav.writeUInt32LE(16000, 28);
  wav.writeUInt16LE(2, 32);
  wav.writeUInt16LE(16, 34);
  wav.write("data", 36);
  wav.writeUInt32LE(1600, 40);
  await p
    .locator("dialog[open] input[multiple]")
    .setInputFiles([
      ...["a.png", "b.png", "five.png"].map((name) => ({ name, mimeType: "image/png", buffer: png })),
      { name: "plan.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4\n%%EOF") },
      { name: "voice.wav", mimeType: "audio/wav", buffer: wav }
    ]);
  await click("Добавить вопросы");
  await area.waitFor({ state: "hidden" });
  const final = await draft();
  assert.equal(final.content.questions.length, 9);
  assert.equal(final.content.structure.length, 9);
  assert.deepEqual(first.content.questions, final.content.questions.slice(0, 7));
  await p.reload();
  await click("Публикация");
  await p.getByText("Опубликовать тест", { exact: true }).waitFor();
  await shot("ready");
  await click("Опубликовать тест");
  await until("publication", async () => (await draft()).publication?.publishedVersion);
  console.log("published", width, 9, errors);
  assert.deepEqual(errors, []);
} catch (e) {
  console.log(p.url(), errors, (await p.locator("body").innerText()).slice(-800));
  throw e;
} finally {
  await browser.close();
}
