import assert from "node:assert/strict";
import { test } from "node:test";
import { ApiTestTakingService as taking } from "../src/lib/ts/backend/test-taking.ts";

function attempt(encoded = false) {
  /** @param {string} value */
  const text = (value) => (encoded ? Buffer.from(value).toString("base64") : value);
  const file = { objectKey: "file-key", fileName: "Пример.pdf", mimeType: "application/pdf", size: 37 };
  return {
    isOk: true,
    obfuscationEnabled: true,
    finishedAt: null,
    questions: [
      {
        questionId: "q",
        content: text("\ufeffЗадание 🧑‍💻 е\u0308\r\n"),
        contentItems: [
          { id: "p", type: "text", data: { html: text("<p><em>Пример</em> &amp; текст</p>") } },
          { id: "f", type: "formula", data: { latex: text("\\frac{1}{2}") } },
          { id: "m", type: "mermaid", data: { source: text("graph TD\n  A --> B") } },
          { id: "c", type: "code", data: { code: text("print('данные')\n"), language: "python" } },
          { id: "a", type: "file", data: { file } }
        ],
        answerPresentation: {
          kind: "Classification",
          choices: [],
          items: [{ id: "i", text: text("Первый") }],
          categories: [{ id: "k", text: null, block: { id: "b", type: "text", data: { html: text("<p>Группа</p>") } } }]
        },
        answer: { i: "k" },
        expectedAnswer: { i: "k" },
        explanation: "Показан разбор"
      },
      {
        questionId: "q2",
        content: text("Сколько?"),
        answerPresentation: {
          kind: "SingleChoice",
          choices: [
            { id: "a", text: text("2") },
            { id: "b", text: text("3") }
          ],
          items: [],
          categories: []
        },
        answer: "a"
      }
    ]
  };
}

test("start and resume restore only display text, including rich blocks and option labels", async () => {
  const request = async () => Response.json(attempt(true));
  assert.deepEqual(await taking.start(request, "token", "session", "key"), attempt());
  assert.deepEqual(await taking.attempt(request, "token", "id"), attempt());
});

test("plain attempts, completed reviews and failures bypass decoding", async () => {
  const plain = { ...attempt(), obfuscationEnabled: false };
  const review = { ...attempt(), finishedAt: "2026-12-10T18:00:01.001Z" };
  const failure = { isOk: false, errKey: "NotFound" };
  for (const data of [plain, review, failure]) {
    const request = async () => Response.json(data, { status: data.isOk ? 200 : 404 });
    assert.deepEqual(await taking.attempt(request, "token", "id"), data);
  }
});

test("invalid question encodings do not reach the renderer", async () => {
  for (const content of ["***", "/w=="]) {
    const data = attempt(true);
    data.questions[0].content = content;
    const result = await taking.attempt(async () => Response.json(data), "token", "id");
    assert.deepEqual(result, { isOk: false, errKey: "FetchErr", fetchErrCase: "InvalidResponse" });
  }
});
