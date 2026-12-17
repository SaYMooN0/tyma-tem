import assert from "node:assert/strict";
import { defaultContent } from "../src/lib/ts/backend/questions.ts";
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
  fixedSlots,
  refreshFilters,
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

test("adding places keeps fixed questions and preserves group identity on edits", () => {
  const questions = Array.from({ length: 12 }, () => newQuestion());
  const ids = questions.map((q) => q.questionId);
  const original = fixed(ids.slice(0, 1));
  const first = compose(original, "Random", ids.slice(1, 4), 1);
  for (const q of questions.slice(1, 4)) q.maxPoints = 4;
  first.created[0].questionDurationSeconds = 90;
  const second = compose(first.next, "Random", ids.slice(4), 5);

  assert.equal(original.length, 1);
  assert.equal(second.next.length, 7);
  assert.equal(new Set(second.next.map((slot) => slot.slotId)).size, 7);
  assert.ok(assignedQuestions(second.next));
  const groups = groupsOf(second.next);
  assert.deepEqual(groups.map(positionLabel), ["1", "2", "3–7"]);
  const bank = new Map(questions.map((q) => [q.questionId, q]));
  const rows = groups.map((group) => ({ ...group, ...settings(group, bank, false, new Set()) }));
  assert.equal(totalScore(rows), 10);
  assert.equal(rows[1].time, 90);
  assert.equal(moveGroup(groups, 2, 1)[6].groupId, first.created[0].groupId);
  const edited = compose(second.next, "Random", ids.slice(1, 4), 2, groups[1]);
  assert.equal(edited.created[0].slotId, first.created[0].slotId);
  assert.equal(edited.created[1].groupId, first.created[0].groupId);
  assert.equal(edited.created[1].questionDurationSeconds, 90);
  assert.equal(groupsOf(edited.next)[1].slots.length, 2);
});

test("adjacent random questions only group if the pool, timer and place coincide", () => {
  const rows = random(["a", "b", "c", "d", "e"], 5);
  rows[0].questionIds.reverse();
  rows[2].questionDurationSeconds = 0;
  rows[3].groupId = crypto.randomUUID();
  assert.deepEqual(
    groupsOf(rows).map((group) => group.slots.length),
    [2, 1, 1, 1]
  );
  assert.deepEqual(
    groupsOf(fixed(["a", "b"])).map((group) => group.slots.length),
    [1, 1]
  );
});

test("question scores, explicit untimed slots and inherited legacy timers remain distinct", () => {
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
  assert.equal(settings(group, bank, true, new Set([b.questionId])).score, undefined);
  group.slot.questionDurationSeconds = 0;

  assert.equal(settings(group, bank, true, new Set([b.questionId])).time, 0);
  assert.equal(settings(group, bank, true, new Set()).score, undefined);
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
  assert.equal(next.next.length, 3);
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

test("category filters follow question edits and three questions at five points total fifteen", () => {
  const questions = Array.from({ length: 5 }, (_, i) => ({
    ...newQuestion(),
    category: i === 4 ? "SQL" : "JS",
    maxPoints: i === 3 ? 1 : 5
  }));
  const structure = random([], 3);
  for (const slot of structure) slot.filter = { points: 5, category: "JS" };
  const content = defaultContent({ questions, structure });
  refreshFilters(content);
  assert.deepEqual(
    content.structure[0].questionIds,
    questions.slice(0, 3).map((q) => q.questionId)
  );
  assert.ok(assignedQuestions(content.structure));
  const bank = new Map(questions.map((q) => [q.questionId, q]));
  const rows = groupsOf(content.structure).map((group) => ({ ...group, ...settings(group, bank, false, new Set()) }));
  assert.equal(totalScore(rows), 15);
  questions[0].maxPoints = 2;
  refreshFilters(content);
  assert.equal(assignedQuestions(content.structure), false);
});

test("quick publication includes each question once in draft order with distinct slots", () => {
  const questions = [newQuestion(), newQuestion()];
  const slots = fixedSlots(questions);
  assert.deepEqual(
    slots.map((slot) => slot.questionIds),
    questions.map((item) => [item.questionId])
  );
  assert.ok(slots.every((slot) => slot.kind === "Fixed"));
  assert.equal(new Set(slots.map((slot) => slot.slotId)).size, questions.length);
});
