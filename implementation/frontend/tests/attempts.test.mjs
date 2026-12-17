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

async function encrypted() {
  const keys = [crypto.getRandomValues(new Uint8Array(32)), crypto.getRandomValues(new Uint8Array(32))];
  const attemptId = crypto.randomUUID();
  const questions = attempt(true).questions;
  const preload = await Promise.all(
    questions.map(async (q, position) => {
      const key = await crypto.subtle.importKey("raw", keys[position], "AES-GCM", false, ["encrypt"]);
      const iv = crypto.getRandomValues(new Uint8Array(12));
      const data = JSON.stringify({ ...q, position, answer: null, explanation: undefined, expectedAnswer: undefined });
      const body = await crypto.subtle.encrypt(
        {
          name: "AES-GCM",
          iv,
          additionalData: new TextEncoder().encode(attemptId + ":" + position)
        },
        key,
        new TextEncoder().encode(data)
      );
      return Buffer.concat([iv, new Uint8Array(body)]).toString("base64");
    })
  );
  const unlocks = keys.map((key, position) => ({
    position,
    attemptId,
    key: Buffer.from(key).toString("base64"),
    answer: null
  }));
  const wire = {
    ...attempt(),
    attemptId,
    questions: [],
    questionCount: 2,
    currentPosition: 0,
    preload,
    unlock: unlocks[0]
  };
  return { wire, unlocks };
}

test("encrypted start, move and refreshed key restore only the current question and discard the key", async () => {
  const { wire, unlocks } = await encrypted();
  const first = await taking.start(
    async (url) => {
      assert.match(String(url), /preload=true/);
      return Response.json(wire);
    },
    "token",
    "session",
    "key"
  );
  if (!first.isOk) assert.fail("Cannot start");
  assert.equal(first.questions.length, 1);
  assert.equal(first.questions[0].content, attempt().questions[0].content);
  assert.equal(first.questions[0].expectedAnswer, undefined);
  assert.equal("unlock" in first, false);
  const next = { ...wire, preload: undefined, currentPosition: 1, unlock: { ...unlocks[1], answer: "a" } };
  const moved = await taking.position(async () => Response.json(next), "token", wire.attemptId, 1, first.preload);
  if (!moved.isOk) assert.fail("Cannot move");
  assert.equal(moved.questions[0].content, "Сколько?");
  assert.equal(moved.questions[0].answer, "a");
  assert.deepEqual(moved.preload, wire.preload);
  const review = await taking.attempt(
    async (url) => {
      assert.match(String(url), /cached=true/);
      return Response.json({ ...next, unlock: { ...next.unlock, expectedAnswer: "b" } });
    },
    "token",
    wire.attemptId,
    undefined,
    moved.preload
  );
  if (!review.isOk) assert.fail("Cannot refresh");
  assert.equal(review.questions[0].expectedAnswer, "b");
});

test("a corrupted packet, mismatched key, position or attempt never reaches the renderer", async () => {
  const { wire, unlocks } = await encrypted();
  const corrupted = Buffer.from(wire.preload[0], "base64");
  corrupted[14] ^= 1;
  for (const invalid of [
    { ...wire, preload: [corrupted.toString("base64"), wire.preload[1]] },
    { ...wire, unlock: { ...wire.unlock, key: unlocks[1].key } },
    { ...wire, currentPosition: 1 },
    { ...wire, attemptId: crypto.randomUUID() },
    { ...wire, preload: undefined }
  ]) {
    const response = await taking.attempt(async () => Response.json(invalid), "token", wire.attemptId);
    assert.deepEqual(response, { isOk: false, errKey: "FetchErr", fetchErrCase: "InvalidResponse" });
  }
});
