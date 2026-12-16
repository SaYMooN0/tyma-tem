import { test } from "node:test";
import assert from "node:assert/strict";
import { assign, moveItem, validAnswer, emptyAnswer } from "../src/lib/components/answer/response.ts";
import { rememberAttempt, progressSteps } from "../src/lib/components/session/attempt-progress.ts";

const options = ["a", "b", "c"].map((id) => ({ id, text: id }));
const groups = ["x", "y", "z"].map((id) => ({ id, text: id }));
/** @param {import("../src/lib/ts/backend/questions").Presentation["kind"]} kind */
const view = (kind) => ({ kind, items: options, categories: groups, choices: groups });

test("ordering moves both ways without modifying the saved order and rejects corrupt drafts", () => {
  const spec = view("Ordering");
  const order = ["x", "y", "z"];
  assert.deepEqual(emptyAnswer(spec), order);
  assert.deepEqual(moveItem(order, 0, 2), ["y", "z", "x"]);
  assert.deepEqual(moveItem(order, 2, 0), ["z", "x", "y"]);
  assert.equal(moveItem(order, 0, -1), order);
  assert.equal(validAnswer(spec, ["x", "x", "z"], true), false);
  assert.equal(validAnswer(spec, ["x", "y"], true), false);
  assert.equal(validAnswer(spec, ["z", "x", "y"]), true);
});
test("matching keeps one-to-one pairs when replacing either endpoint, with incomplete drafts", () => {
  const spec = view("Matching");
  const original = { a: "x", b: "y", c: "z" };
  const updated = assign(original, "c", "x", true);
  assert.deepEqual(updated, { b: "y", c: "x" });
  assert.deepEqual(assign(updated, "b"), { c: "x" });
  assert.equal(validAnswer(spec, updated, true), true);
  assert.equal(validAnswer(spec, updated), false);
  assert.equal(validAnswer(spec, original), true);
  assert.equal(validAnswer(spec, { ...original, b: "x" }, true), false);
  assert.equal(validAnswer(spec, { other: "z" }, true), false);
});
test("classification allows many items per group and returning an item to the pool", () => {
  const spec = view("Classification");
  const all = assign({ a: "x", b: "y", c: "z" }, "a", "y");
  assert.equal(validAnswer(spec, all), true);
  assert.deepEqual(assign(all, "a", ""), { b: "y", c: "z" });
  assert.equal(validAnswer(spec, { a: "stale" }, true), false);
});
test("choice and text drafts validate against delivered choices and preserve numeric strings", () => {
  assert.equal(validAnswer(view("MultipleChoice"), []), false);
  assert.equal(validAnswer(view("MultipleChoice"), [], true), true);
  assert.equal(validAnswer(view("MultipleChoice"), ["x", "z"]), true);
  assert.equal(validAnswer(view("SingleChoice"), "a"), false);
  assert.equal(validAnswer(view("SingleChoice"), "x"), true);
  for (const input of ["0010", "-1,4", "текст\nтекст"]) assert.equal(validAnswer(view("FreeInput"), input), true);
  for (const input of [" ", "x".repeat(4001), "x\0", 10]) assert.equal(validAnswer(view("FreeInput"), input), false);
});
test("progress separates skipped, answered and current questions without exposing restricted navigation", () => {
  const question = { questionId: "q", position: 0, maxScore: 1, answerPresentation: view("SingleChoice") };
  const attempt = {
    attemptId: "a",
    sessionId: "s",
    attemptNumber: 1,
    currentPosition: 0,
    questionCount: 4,
    answeredCount: 1,
    allowAnswerEditing: true,
    questions: [{ ...question, answer: "x" }],
    startedAt: "",
    serverTime: "",
    monitoringEnabled: true,
    obfuscationEnabled: false
  };
  for (const navigation of /** @type {const} */ (["FreeNavigation", "OnlyForward", "SharedAndControlled"])) {
    const first = { ...attempt, navigation };
    const resumed = {
      ...first,
      currentPosition: 2,
      answeredPositions: [0],
      questions: [{ ...question, position: 2 }]
    };
    const freshSteps = progressSteps(resumed, rememberAttempt({}, resumed));
    assert.equal(freshSteps[0].answered, true);
    assert.equal(freshSteps[1].skipped, navigation !== "FreeNavigation");
    assert.equal(freshSteps[2].current, true);
    const visits = rememberAttempt(rememberAttempt({}, first), {
      ...first,
      currentPosition: 1,
      questions: [{ ...question, position: 1 }]
    });
    const steps = progressSteps({ ...first, currentPosition: 2 }, visits);
    assert.equal(steps[0].answered, true);
    assert.equal(steps[1].skipped, true);
    assert.equal(steps[2].current, true);
    assert.equal(steps[2].available, false);
    assert.equal(steps[3].skipped, false);
    assert.equal(steps[3].available, navigation === "FreeNavigation");
    assert.equal(steps[0].available, navigation === "FreeNavigation");
  }
});
