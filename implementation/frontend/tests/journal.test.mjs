import test from "node:test";
import assert from "node:assert/strict";
import { overview, timeline } from "../src/lib/monitoring/timeline.ts";
import { distribution, matchesLog } from "../src/lib/monitoring/signals.ts";

const catalog = ["a", "b", "c"].map((id) => ({ id, title: "Вопрос " + id }));
const at = "2026-01-01T10:00:00Z";
/** @param {number} i @param {string} studentId @param {string} questionId @param {import("../src/lib/monitoring/events.ts").EventRow["signal"]} signal */
function row(i, studentId, questionId, signal) {
  return {
    eventId: "event" + i,
    studentId,
    questionId,
    signal,
    attemptId: studentId + "1",
    occurredAt: at,
    receivedAt: at,
    sequence: i + 1,
    pageInstanceId: "page"
  };
}
test("Пустой журнал сохраняет порядок номеров и не выдумывает сигналы", () => {
  const data = distribution([], catalog);
  assert.deepEqual(
    data.questions.map((q) => [q.number, q.total]),
    [
      [1, 0],
      [2, 0],
      [3, 0]
    ]
  );
  assert.equal(data.total, 0);
  assert.equal(data.people, 0);
  assert.deepEqual(distribution([], []).ranked, []);
});

test("Разный порядок вопросов в вариантах, повторная попытка и совпадающие позиции", () => {
  const steps = [
    { kind: "Answered", studentId: "s", attemptId: "s1", attemptNumber: 1, questionId: "a", position: 0, at },
    { kind: "Answered", studentId: "s", attemptId: "s2", attemptNumber: 2, questionId: "a", position: 2, at },
    { kind: "Navigated", studentId: "v", attemptId: "v1", attemptNumber: 1, questionId: "b", position: 0, at }
  ];
  const entries = timeline(/** @type {import("../src/lib/monitoring/timeline.ts").Step[]} */ (steps), [
    row(0, "s", "a", { type: "page_hidden", visibilityState: "hidden" }),
    { ...row(1, "s", "a", { type: "text_copied", region: "test", characterCount: 3 }), attemptId: "s2" },
    row(2, "v", "b", { type: "screenshot_suspected", method: "shortcut", shortcut: "PrintScreen" }),
    row(3, "v", "a", { type: "text_selected", region: "other", characterCount: 1 }),
    row(4, "v", "a", { type: "page_visible", visibilityState: "visible", durationMs: 251 }),
    row(5, "s", "a", { type: "window_focused", focused: true, durationMs: 312 })
  ]);
  const data = distribution(entries, catalog);
  assert.equal(data.total, 4);
  assert.equal(data.people, 2);
  assert.equal(data.ranked[0].number, 1);
  assert.deepEqual(data.ranked[0].counts, [1, 1, 1, 0]);
  assert.deepEqual(data.ranked[1].counts, [0, 0, 0, 1]);
  assert.equal(data.ranked[0].people.size, 2);
  assert.equal(data.ranked[0].people.get("s"), 2);
  assert.equal(overview(entries, []).get("s")?.signals, 2);
  assert.deepEqual(
    entries.filter((e) => matchesLog(e, "question", "a", "s")).map((e) => e.position),
    [0, 2]
  );
  assert.equal(entries.filter((e) => matchesLog(e, "signals", "", "")).length, 4);
  assert.equal(entries.filter((e) => matchesLog(e, "flow", "", "")).length, 3);
  assert.equal(entries.filter((e) => matchesLog(e, "all", "", "")).length, 9);
});
test("10 сигналов одного студента и по одному от десяти студентов различимы", () => {
  const entries = timeline(
    [],
    Array.from({ length: 20 }, (_, i) =>
      row(i, i < 10 ? "one" : "student" + i, i < 10 ? "a" : "b", { type: "window_blurred", focused: false })
    )
  );
  const data = distribution(entries, catalog);
  assert.deepEqual(
    data.ranked.map((q) => [q.id, q.total, q.people.size]),
    [
      ["b", 10, 10],
      ["a", 10, 1],
      ["c", 0, 0]
    ]
  );
  assert.deepEqual(
    data.questions.map((q) => q.id),
    ["a", "b", "c"]
  );
});
test("Длинный тест, 10 000 сигналов и запоздалая запись не меняют предыдущий срез", () => {
  const questions = Array.from({ length: 100 }, (_, i) => ({ id: String(i), title: String(i) }));
  const entries = timeline(
    [],
    Array.from({ length: 10000 }, (_, i) =>
      row(i, String(i % 91), String(i % 100), { type: "page_reloaded", navigationType: "reload" })
    )
  );
  const data = distribution(entries, questions);
  const latest = distribution(
    [...entries, ...timeline([], [row(10000, "new", "unknown", { type: "page_hidden", visibilityState: "hidden" })])],
    questions
  );
  assert.equal(data.total, 10000);
  assert.equal(data.people, 91);
  assert.equal(data.questions.length, 100);
  assert.ok(data.questions.every((q) => q.total === 100));
  assert.equal(latest.total, 10001);
  assert.equal(latest.byId.get("unknown")?.number, undefined);
  assert.equal(latest.byId.get("unknown")?.total, 1);
});
