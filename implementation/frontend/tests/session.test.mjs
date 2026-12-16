import test from "node:test";
import assert from "node:assert/strict";
import {
  asDate,
  boundary,
  checkPeriod,
  duration,
  groupCount,
  schedule,
  sessionName
} from "../src/lib/components/assignment/period.ts";
import { matches, activity, conditions } from "../src/lib/components/session/roster.ts";
import { participantSelection } from "../src/lib/components/assignment/participant-selection.ts";

const manual = boundary();
/** @param {string} date
 * @param {string} time
 * @returns {import("../src/lib/components/assignment/period").Boundary}
 */
const at = (date, time) => ({ date, time, mode: "Scheduled" });

test("Название и состав используют только индивидуальные назначения вне групп", () => {
  const roster = participantSelection(
    ["А", "Б"],
    ["a", "b", "b"],
    new Map([
      ["А", { groupId: "А", studentCount: 5 }],
      ["Б", { groupId: "Б", studentCount: 3 }]
    ]),
    new Map([
      ["a", { userId: "a", firstName: "Иван", lastName: "Ежов", middleName: "", groupId: "А", role: "Student" }],
      ["b", { userId: "b", firstName: "Иван", lastName: "Ежов", middleName: "", groupId: "В", role: "Student" }]
    ])
  );
  assert.equal(roster.total, 9);
  assert.equal(
    sessionName("Основы SQL", manual, manual, roster.selectedGroups.size, roster.individuals.size),
    "2 группы и 1 чел., Основы SQL"
  );
  assert.deepEqual([1, 4, 5, 11, 14, 21, 32].map(groupCount), [
    "1 группа",
    "4 группы",
    "5 групп",
    "11 групп",
    "14 групп",
    "21 группа",
    "32 группы"
  ]);
  assert.equal(
    sessionName("SQL", at("09.12.2026", "12:12"), at("09.12.2026", "14:00"), 2, 3),
    "Среда, 2 группы и 3 чел., SQL"
  );
  assert.equal(
    sessionName("SQL", at("12.12.2026", "12:12"), at("14.01.2027", "00:00"), 0, 1),
    "12 дек – 14 янв, 1 чел., SQL"
  );
  assert.ok(sessionName("Я".repeat(200), manual, manual, 1, 3).length <= 200);
});
test("Время вводится в локальном формате, повторное сохранение сохраняет секунды", () => {
  const iso = "2027-01-03T18:17:42.123Z";
  const point = boundary(iso);
  assert.equal(schedule(point, iso).at, iso);
  assert.equal(asDate(point)?.getTime(), Date.parse(iso) - 42123);
  assert.deepEqual(schedule({ ...point, mode: "Manual" }, iso), { mode: "Manual" });
  const start = asDate(at("31.12.2026", "23:45")),
    end = asDate(at("02.01.2027", "01:00"));
  assert.ok(start && end);
  assert.equal(duration(start, end), "1 дн. 1 ч 15 мин");
});
test("Проверка периода отличает неверную дату, время и порядок границ", () => {
  const now = new Date(2026, 0, 1),
    later = at("02.01.2026", "13:00");
  assert.equal(checkPeriod(at("29.02.2026", "10:00"), manual, now)?.part, "дата");
  assert.equal(checkPeriod(manual, at("10.03.2027", "24:00"), now)?.part, "время");
  assert.equal(checkPeriod(later, later, now)?.field, "end");
  assert.equal(checkPeriod(manual, later, now), null);
  assert.equal(checkPeriod(later, manual, now), null);
  assert.equal(checkPeriod(manual, at("31.12.2025", "23:59"), now)?.field, "end");
});
test("Сводка различает подключение, сдачу, повторную попытку и снятие с назначения", () => {
  const base = {
    studentId: "a",
    attemptsUsed: 0,
    eligible: true,
    connected: true,
    attemptId: null,
    submittedAttempts: 0
  };
  const done = { ...base, submittedAttempts: 1 },
    again = { ...done, attemptId: "a" };
  assert.equal(matches(base, "connected", false), true);
  assert.equal(matches(base, "connected", true), false);
  assert.equal(matches({ ...done, eligible: false }, "assigned", false), false);
  assert.equal(matches(done, "finished", false), true);
  assert.equal(matches(again, "finished", false), false);
  assert.equal(matches(again, "active", false), true);
  assert.equal(activity(base, true), "Не приступал");
  assert.equal(activity(again, false), "Проходит тест");
  assert.equal(conditions(null), "Без ограничения попыток");
  assert.equal(conditions(11), "11 попыток");
});
