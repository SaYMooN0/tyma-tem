import assert from "node:assert/strict";
import { test } from "node:test";
import { writeUnconfirmed } from "../src/lib/ts/backend-result.ts";
import {
  confirmation,
  corrections,
  groupIssues,
  issueCount,
  issuesFor
} from "../src/lib/components/draft/publication.ts";

test("publication groups blockers by destination and keeps all messages", () => {
  const groups = groupIssues([
    { path: "questions[1].content", message: "Текст", question: 1 },
    { path: "questions[0].choices", message: "Варианты", question: 0 },
    { path: "questions[1].expectedAnswer", message: "Ответ", question: 1 },
    { path: "structure[2].questionIds", message: "Вопросы слота" },
    { path: "settings.resultVisibility.at", message: "Дата" },
    { path: "content", message: "Размер содержимого" }
  ]);
  assert.deepEqual(
    groups.map((block) => [block.tab, block.title, block.messages]),
    [
      ["questions", "Вопрос 2", ["Текст", "Ответ"]],
      ["questions", "Вопрос 1", ["Варианты"]],
      ["structure", "Структура · Позиция 3", ["Вопросы слота"]],
      ["main", "Главное", ["Дата"]],
      ["questions", "Вопросы", ["Размер содержимого"]]
    ]
  );
  assert.deepEqual([1, 3, 5, 11, 22].map(issueCount), ["1 ошибку", "3 ошибки", "5 ошибок", "11 ошибок", "22 ошибки"]);
});

test("structure links retain the zero-based slot and a distinct visible position", () => {
  const blocks = groupIssues(
    issuesFor({
      "structure[3].questionIds": ["Выберите вопросы"],
      "structure[4].questionIds": ["Выберите вопросы"],
      "questions[0].content": ["Заполните текст"]
    })
  );
  assert.deepEqual(
    blocks.map((block) => block.title),
    ["Структура · Позиция 4", "Структура · Позиция 5", "Вопрос 1"]
  );
  assert.deepEqual(
    blocks.map((block) => block.position),
    [3, 4, undefined]
  );
  assert.equal(blocks[2].question, 0);
});

test("a lost response requires reconciliation, a rejected request does not", () => {
  for (const errKey of ["FetchErr", "InternalError", "Unavailable"]) assert.equal(writeUnconfirmed({ errKey }), true);
  for (const errKey of ["RouteNotFound", "DraftRevisionChanged", "Validation"])
    assert.equal(writeUnconfirmed({ errKey }), false);
});

test("only the requested revision and confirmed version can finish publication", () => {
  const pending = { draftRevision: 7, publicationId: "job" };
  const complete = { revision: 7, publication: { ...pending, publishedVersion: "version" } };
  assert.deepEqual(confirmation(7, undefined, { revision: 7, publication: pending }), {
    stateName: "waiting",
    publicationId: "job"
  });
  assert.deepEqual(confirmation(7, "job", { revision: 7 }), { stateName: "waiting", publicationId: "job" });
  assert.equal(
    confirmation(7, undefined, { revision: 7, publication: { ...complete.publication, draftRevision: 6 } }).stateName,
    "ready"
  );
  assert.equal(confirmation(7, "other", complete).stateName, "stale");
  assert.equal(confirmation(7, "job", { ...complete, revision: 8 }).stateName, "stale");
  for (const id of ["job", undefined]) {
    assert.deepEqual(confirmation(7, id, complete), { stateName: "published", version: "version" });
  }
});

test("repeated publication issues keep one direct link per question and field", () => {
  const rows = corrections(
    issuesFor({
      "questions[1].expectedAnswer": ["Ответ", "Ответ"],
      "questions[7].expectedAnswer": ["Ответ"],
      "questions[7].choices": ["Варианты"],
      "structure[3].maxPoints": ["Баллы"]
    })
  );
  assert.equal(rows.length, 3);
  assert.deepEqual(
    rows[0].targets.map((target) => target.question),
    [1, 7]
  );
  assert.equal(rows[1].targets[0].path, "questions[7].choices");
  assert.equal(rows[2].targets[0].position, 3);
});
