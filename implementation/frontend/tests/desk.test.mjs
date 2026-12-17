import test from "node:test";
import assert from "node:assert/strict";
import { overview, timeline } from "../src/lib/monitoring/timeline.ts";
import { status, nextWork, matchesPerson } from "../src/lib/components/grading/sheet.ts";
import { historyRows } from "../src/lib/components/history/review.ts";

test("Сигнал относится к своей попытке и вопросу при разных часовых поясах клиента и сервера", () => {
  const base = { studentId: "s", attemptId: "a", attemptNumber: 2 };
  const items = timeline(
    [
      { ...base, kind: "Started", at: "2026-01-01T10:00:00+03:00" },
      { ...base, kind: "Answered", at: "2026-01-01T10:00:02.701+03:00", questionId: "q", position: 2 },
      { ...base, kind: "Submitted", at: "2026-01-01T10:00:04+03:00" }
    ],
    [
      {
        ...base,
        eventId: "signal",
        sequence: 1,
        pageInstanceId: "page",
        questionId: "q",
        occurredAt: "2026-01-01T07:00:02.700Z",
        receivedAt: "2026-01-01T07:00:03Z",
        signal: { type: "page_hidden", visibilityState: "hidden" }
      }
    ]
  );
  assert.deepEqual(
    items.map((item) => item.kind),
    ["Started", "page_hidden", "Answered", "Submitted"]
  );
  assert.equal(items[1].position, 2);
  assert.equal(items[1].attemptNumber, 2);
  const people = overview(items, ["s", "s2"]);
  assert.equal(people.get("s2")?.attempts.size, 0);
  assert.equal(people.get("s")?.signals, 1);
  assert.equal(people.get("s")?.submitted, 1);
});
test("Вторая работа на проверке имеет приоритет над уже выставленным итогом", () => {
  assert.equal(
    status({
      status: "Graded",
      attempts: [
        { status: "Graded", attemptId: "a" },
        { status: "Pending", attemptId: "b" }
      ]
    }),
    "Pending"
  );
  assert.equal(nextWork(["a", "b", "c"], "b"), "c");
  assert.equal(nextWork(["a", "b", "c"], "c"), "a");
  assert.equal(nextWork(["a"], "a"), undefined);
  assert.equal(matchesPerson("ефр   эФбо-01", "Анна Ефрёмова", "ЭФБО-01-24"), true);
  assert.equal(matchesPerson("ефремова", "Анна Ефрёмова"), true);
  assert.equal(matchesPerson("ефремова эФбо-02", "Анна Ефрёмова", "ЭФБО-01-24"), false);
});
test("История сортирует по последней сдаче и ищет по обоим названиям", () => {
  const row = {
    sessionId: "s",
    testName: "Алгоритмы",
    sessionName: "Бинарный поиск",
    studentId: "x",
    submittedAttemptCount: 1,
    status: "Submitted",
    resultsVisible: false,
    overridden: false,
    attempts: [{ attemptId: "a", status: "Submitted", finishedAt: "2026-02-01T09:00:00Z" }]
  };
  const other = {
    ...row,
    sessionId: "t",
    sessionName: "Кучи",
    attempts: [{ ...row.attempts[0], finishedAt: "2026-02-02T09:00:00Z" }]
  };
  assert.deepEqual(historyRows([row, other], null, ""), [other, row]);
  assert.deepEqual(historyRows([row, other], null, "поиск АЛГ"), [row]);
  assert.deepEqual(historyRows([row, other], "s", "Кучи"), []);
});
