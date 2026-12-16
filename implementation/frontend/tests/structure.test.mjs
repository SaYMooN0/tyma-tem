import assert from "node:assert/strict";
import { test } from "node:test";
import {
  changeKind,
  losesAnswers,
  matches,
  newQuestion,
  timerSeconds,
  timerValue,
  withoutQuestion
} from "../src/lib/components/draft/questions.ts";
import {
  assignedQuestions,
  compose,
  groupsOf,
  moveGroup,
  positionLabel,
  settings,
  totalScore
} from "../src/lib/components/draft/structure.ts";

/** @param {string[]} ids */
const fixed = (ids) => compose([], "Fixed", ids, 1).next;
/** @param {string[]} ids @param {number} count */
const random = (ids, count) => compose([], "Random", ids, count).next;

test("converting automatic entries to groups keeps the first position and the original question bank", () => {
  const questions = Array.from({ length: 12 }, () => newQuestion());
  const ids = questions.map((q) => q.questionId);
  const original = fixed(ids);
  const first = compose(original, "Random", ids.slice(1, 4), 1);
  first.created[0].maxPoints = 4;
  first.created[0].questionDurationSeconds = 90;
  const second = compose(first.next, "Random", ids.slice(4), 5);
  assert.equal(first.removed.length, 3);
  assert.equal(original.length, 12);
  assert.equal(second.next.length, 7);
  assert.equal(new Set(second.next.map((slot) => slot.slotId)).size, 7);
  assert.ok(assignedQuestions(second.next));
  const groups = groupsOf(second.next);
  assert.deepEqual(groups.map(positionLabel), ["1", "2", "3–7"]);
  const bank = new Map(questions.map((q) => [q.questionId, q]));
  const rows = groups.map((group) => ({ ...group, ...settings(group, bank, false, new Set()) }));
  assert.equal(totalScore(rows), 10);
  assert.equal(rows[1].time, 90);
  assert.equal(moveGroup(groups, 2, 1)[6].maxPoints, 4);
  const edited = compose(second.next, "Random", ids.slice(1, 4), 2, groups[1]);
  assert.equal(edited.created[0].slotId, first.created[0].slotId);
  assert.equal(edited.created[1].maxPoints, 4);
  assert.equal(edited.created[1].questionDurationSeconds, 90);
  assert.equal(groupsOf(edited.next)[1].slots.length, 2);
});

test("adjacent random questions only group if the pool, timer and score coincide", () => {
  const rows = random(["a", "b", "c", "d", "e"], 5);
  rows[0].questionIds.reverse();
  rows[2].questionDurationSeconds = 0;
  rows[3].maxPoints = 1;
  assert.deepEqual(
    groupsOf(rows).map((group) => group.slots.length),
    [2, 1, 1, 1]
  );
  assert.deepEqual(
    groupsOf(fixed(["a", "b"])).map((group) => group.slots.length),
    [1, 1]
  );
});

test("slot overrides, explicit untimed slots and inherited legacy timers remain distinct", () => {
  const q = { ...newQuestion(), questionDurationSeconds: 30, maxPoints: 1.5 };
  const b = { ...newQuestion(), questionDurationSeconds: 90, maxPoints: 3 };
  const bank = new Map([
    [q.questionId, q],
    [b.questionId, b]
  ]);
  const [group] = groupsOf(random([q.questionId, b.questionId], 1));
  assert.equal(settings(group, bank, false, new Set()).time, 0);
  assert.equal(settings(group, bank, true, new Set()).time, undefined);
  assert.equal(settings(group, bank, true, new Set([b.questionId])).time, 30);
  assert.equal(settings(group, bank, true, new Set([b.questionId])).score, 1.5);
  group.slot.questionDurationSeconds = 0;
  group.slot.maxPoints = 4;
  assert.equal(settings(group, bank, true, new Set([b.questionId])).time, 0);
  assert.equal(settings(group, bank, true, new Set()).score, 4);
  assert.equal(q.maxPoints, 1.5);
  assert.equal(q.questionDurationSeconds, 30);
});

test("overlapping groups use distinct questions, editing a pool preserves existing fixed assignments", () => {
  const slots = [...random(["a", "b", "c"], 2), ...fixed(["a"]), ...random(["c", "d"], 1)];
  assert.ok(assignedQuestions(slots));
  assert.ok(!assignedQuestions(withoutQuestion(slots, "d")));
  assert.ok(!assignedQuestions([...slots, ...fixed(["d"])]));
  const [first] = groupsOf(slots);
  const next = compose(slots, "Random", ["b", "a", "c"], 1, first);
  assert.equal(next.removed.length, 0);
  assert.equal(next.next[1].kind, "Fixed");
  assert.ok(
    assignedQuestions(
      random(
        Array.from({ length: 100 }, (_, i) => String(i)),
        100
      )
    )
  );
});

test("invalid draft timer never reopens as a valid minute", () => {
  assert.equal(timerSeconds(timerValue(-1)), undefined);
  assert.equal(timerSeconds({ minutes: "0", seconds: "60" }), undefined);
  assert.equal(timerSeconds({ minutes: "0", seconds: "1" }), 1);
  assert.equal(timerSeconds(timerValue(86400)), 86400);
  assert.equal(timerSeconds(timerValue(86401)), undefined);
});

test("changing type preserves compatible keys and warns before losing a key or a duplicate pair", () => {
  const single = newQuestion();
  const id = single.choices?.[0].id;
  assert.ok(id);
  single.expectedAnswer = id;
  const multiple = changeKind(single, "MultipleChoice");
  assert.ok(!losesAnswers(single, multiple));
  assert.deepEqual(multiple.expectedAnswer, [id]);
  assert.equal(changeKind(multiple, "SingleChoice").expectedAnswer, id);
  assert.ok(losesAnswers(single, changeKind(single, "Ordering")));
  const grouped = changeKind(single, "Classification");
  assert.ok(grouped.items);
  grouped.expectedAnswer = Object.fromEntries(grouped.items.map((item) => [item.id, id]));
  const matching = changeKind(grouped, "Matching");
  assert.ok(losesAnswers(grouped, matching));
  assert.deepEqual(matching.expectedAnswer, { [grouped.items[0].id]: id });
});

test("question copies are independent, filter matches number, source test and text", () => {
  const original = { ...newQuestion(), content: "Очередь и стек" };
  const copy = newQuestion(original);
  assert.notEqual(copy.questionId, original.questionId);
  assert.notEqual(copy.choices, original.choices);
  assert.ok(matches(copy, " № 18 ", 17));
  assert.ok(matches(copy, "СТЕК"));
  assert.ok(matches(copy, "АЛГОРИТМЫ", undefined, "Алгоритмы"));
});
