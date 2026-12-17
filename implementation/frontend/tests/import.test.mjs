import { test } from "node:test";
import assert from "node:assert/strict";
import {
  parseImport,
  examples,
  attachmentExamples,
  prompt,
  appendImport
} from "../src/lib/components/draft/import-json.ts";
import { defaultContent, kinds } from "../src/lib/ts/backend/questions.ts";
import { fastRoute } from "../hot-proxy.mjs";

test("topic category is independent of answer groups", () => {
  const source = { ...examples.find((q) => q.kind === "Classification"), category: "Информатика" };
  const question = parseImport(JSON.stringify({ questions: [source] }), 1).questions[0];
  assert.equal(question.category, "Информатика");
  assert.ok(question.categories?.length);
});

test("teacher prompt examples import with fresh local IDs and complete keys", () => {
  const cases = prompt.split("\n").filter((line) => line.startsWith('{"questions":'));
  assert.equal(cases.length, 2);
  const a = parseImport(cases[0], 100);
  const b = parseImport(cases[1], 100);
  assert.deepEqual(new Set(a.questions.map((q) => q.kind)), new Set(kinds));
  assert.equal(a.questions[0].expectedAnswer, a.questions[0].choices?.[1].id);
  assert.equal(a.questions[2].items?.length, 2);
  assert.deepEqual(
    Object.values(a.questions[2].expectedAnswer ?? {}),
    a.questions[2].choices?.map((c) => c.id).reverse()
  );
  assert.equal(b.attachments.size, 5);
  const draft = appendImport(defaultContent({ name: "Опрос" }), a.questions);
  const combined = appendImport(draft, b.questions);
  assert.equal(draft.questions.length, 7);
  assert.equal(combined.structure.length, 9);
  assert.deepEqual(
    combined.structure.map((s) => s.questionIds[0]),
    combined.questions.map((q) => q.questionId)
  );
  assert.notEqual(parseImport(cases[0], 100).questions[0].questionId, a.questions[0].questionId);
});

test("reject malformed files, incompatible grading and out-of-range references before saving", () => {
  for (const entry of [
    null,
    {},
    { ...examples[0], answer: 0 },
    { ...examples[0], answer: 1.5 },
    { ...examples[0], extra: true },
    { ...examples[0], mode: "Proportional" },
    { ...examples[1], answer: [1, 1] },
    { ...examples[2], answer: [1, 1] },
    { ...examples[4], answer: [2, 1] },
    { ...examples[5], mode: "Manual" },
    { ...examples[6], blocks: [{ file: "../example" }] },
    { ...attachmentExamples[0], choices: ["A", { audio: "x.mp3" }] }
  ]) {
    assert.throws(() => parseImport(JSON.stringify({ questions: [examples[0], entry] }), 10), /Вопрос 2/);
  }
  assert.throws(() => parseImport('{"questions":[]}', 10));
  assert.throws(() => parseImport("[]", 10));
  assert.throws(() => parseImport(JSON.stringify({ questions: examples }), 6));
});

test("imported text is escaped and file references can only originate in an explicit upload", () => {
  const question = { ...examples[0], blocks: ["<b> & x", { file: "one.pdf" }, { file: "one.pdf" }] };
  const result = parseImport(JSON.stringify({ questions: [question] }), 1);
  const block = result.questions[0].contentItems?.[0];
  assert.ok(block?.type === "text" && block.data.html.includes("&lt;b&gt; &amp; x"));
  assert.deepEqual(result.attachments.get("one.pdf")?.targets, [{ file: null }, { file: null }]);
});

test("fast proxy has a fixed public path set and drops privileged, cookie and forwarding headers", () => {
  const id = crypto.randomUUID();
  const url = "/api/test-taking/attempts/" + id + "/answers/" + crypto.randomUUID() + "?preload=true";
  const headers = {
    authorization: "Bearer example",
    "x-internal-key": "ignored",
    cookie: "ignored",
    "x-forwarded-host": "ignored"
  };
  const route = fastRoute("PUT", url, headers);
  assert.equal(route?.hostname, "test-taking");
  assert.equal(route?.path, url.slice("/api/test-taking".length));
  assert.deepEqual(route?.headers, { authorization: headers.authorization });
  for (const invalid of [
    "/api/test-taking/internal/attempts/" + id,
    url.replace("?", "/../?"),
    url.replace(id, ".."),
    url.replace("test-taking", "identity-service")
  ]) {
    assert.equal(fastRoute("PUT", invalid, headers), undefined);
  }
  assert.equal(fastRoute("PUT", url, { "content-length": "600000", ...headers }), undefined);
  assert.equal(fastRoute("PUT", url, {}), undefined);
  assert.equal(fastRoute("GET", url, headers), undefined);
});
