import assert from "node:assert/strict";
import { test } from "node:test";
import { draftTabUrl, newQuestion, questionCursor } from "../src/lib/components/draft/questions.ts";

test("the questions tab opens the overview and retains the draft's return address", () => {
  const draft = "https://example.test/drafts/1?from=%2Fdrafts%3Fq%3Ddemo";
  const editor = draftTabUrl(draft, "questions", "b");
  assert.equal(editor.searchParams.get("question"), "b");
  for (const tab of ["structure", "main", "publication", "questions"]) {
    const next = draftTabUrl(editor.href, tab);
    assert.equal(next.searchParams.get("tab"), tab);
    assert.equal(next.searchParams.has("question"), false);
    assert.equal(next.searchParams.get("from"), "/drafts?q=demo");
  }
});

test("a missing or deleted ID cannot silently select a different question", () => {
  const first = newQuestion();
  const second = newQuestion(first);
  assert.equal(questionCursor([], first.questionId), undefined);
  assert.equal(questionCursor([first], null), undefined);
  assert.equal(questionCursor([second], first.questionId), undefined);
});

test("neighbors follow stable question IDs, including copies, after editing or deleting a question", () => {
  const first = newQuestion();
  assert.ok(first.choices);
  first.choices[0].text = "Исходный ответ";
  const copy = newQuestion(first);
  const last = newQuestion();
  const questions = [first, copy, last];
  assert.ok(copy.choices);
  copy.choices[0].text = "Новый ответ";
  assert.equal(first.choices[0].text, "Исходный ответ");
  assert.deepEqual(questionCursor(questions, copy.questionId), {
    index: 1,
    previous: first.questionId,
    next: last.questionId
  });
  questions.shift();
  assert.deepEqual(questionCursor(questions, copy.questionId), {
    index: 0,
    previous: undefined,
    next: last.questionId
  });
  assert.equal(questionCursor(questions, last.questionId)?.next, undefined);
});
