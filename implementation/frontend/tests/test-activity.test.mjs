import assert from "node:assert/strict";
import { test } from "node:test";
import { attempts, byTest, live, matchingTests, sessions } from "../src/lib/ts/test-activity.ts";

test("Statistics separate versions, scheduled sessions, live sessions and submissions", () => {
  const counts = byTest([
    { testId: "a", status: "Scheduled", attempts: 0 },
    { testId: "a", status: "Running", attempts: 1 },
    { testId: "a", status: "Paused", attempts: 0 },
    { testId: "a", status: "Finished", attempts: 3 },
    { testId: "a", status: "Cancelled", attempts: 0 },
    { testId: "b", status: "Ready", attempts: 0 },
    { testId: "b", status: "Preparing", attempts: 0 }
  ]);
  assert.deepEqual(counts.get("a"), { planned: 1, live: 2, finished: 1, attempts: 4 });
  assert.deepEqual(counts.get("b"), { planned: 0, live: 2, finished: 0, attempts: 0 });
});
test("Empty activity and Russian plural forms", () => {
  assert.equal(attempts(0), "Тест ещё не проходили");
  assert.equal(sessions(0, false), "Предстоящих сессий нет");
  assert.equal(sessions(0, true), "Проведённых сессий нет");
  assert.equal(sessions(2, true), "2 проведённые сессии");
  assert.equal(attempts(11), "11 завершённых попыток");
  assert.equal(live(1), "Идёт сессия");
  assert.equal(live(3), "Идут 3 сессии");
});
test("Archive uses archive date, natural title order and only completed sessions", () => {
  const cards = [
    { testId: "a", archived: true, name: "Раздел 10", publishedAt: "2026-03-01", archivedAt: "2026-04-01" },
    { testId: "b", archived: true, name: "Раздел 2", publishedAt: "2026-01-01", archivedAt: "2026-05-01" }
  ];
  const counts = byTest([{ testId: "a", status: "Finished", attempts: 2 }]);
  assert.equal(matchingTests(cards, " РАЗДЕЛ ", "date-desc", counts)[0].testId, "b");
  assert.equal(matchingTests(cards, "", "name-asc", counts)[0].testId, "b");
  assert.equal(matchingTests(cards, "", "sessions-desc", counts)[0].testId, "a");
  assert.equal(matchingTests(cards, "", "attempts-desc", counts)[0].testId, "a");
  assert.equal(matchingTests(cards, "нет", "date-asc", counts).length, 0);
});
