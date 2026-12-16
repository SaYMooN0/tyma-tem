import { test } from "node:test";
import assert from "node:assert/strict";
import { filterStudents, participantSelection } from "../src/lib/components/assignment/participant-selection.ts";

const first = "ЭФБО-01-24";
const second = "ЭФБО-02-24";
const groups = new Map([
  [first, { groupId: first, studentCount: 27 }],
  [second, { groupId: second, studentCount: 19 }]
]);

/** @type {Map<string,import("../src/lib/ts/backend/identity").User>} */
const students = new Map([
  [
    "a",
    { userId: "a", role: "Student", groupId: first, firstName: "Андрей", middleName: "Иванович", lastName: "Петров" }
  ],
  [
    "b",
    { userId: "b", role: "Student", groupId: second, firstName: "Анна", middleName: "Ивановна", lastName: "Петрова" }
  ]
]);

test("choosing, removing and re-adding a group preserves explicit choices and counts each student once", () => {
  const explicit = ["a", "b", "a"];
  const both = participantSelection([first, second, first], explicit, groups, students);
  assert.equal(both.total, 46);
  assert.equal(both.individuals.size, 0);

  const one = participantSelection([first], explicit, groups, students);
  assert.equal(one.total, 28);
  assert.deepEqual([...one.individuals], ["b"]);

  const neither = participantSelection([], explicit, groups, students);
  assert.deepEqual([...neither.individuals], ["a", "b"]);
  assert.equal(neither.total, 2);
  assert.deepEqual(participantSelection([first], explicit, groups, students), one);
});

test("incomplete metadata cannot yield an apparently valid total on edit", () => {
  const missingGroup = participantSelection([first, "deleted"], ["b"], groups, students);
  const missingPerson = participantSelection([second], ["missing"], groups, students);
  for (const result of [missingGroup, missingPerson]) {
    assert.equal(result.missing, true);
    assert.equal(result.total, 0);
  }
  assert.equal(missingPerson.individuals.has("missing"), true);
  assert.equal(participantSelection([], [], groups, students).missing, false);
});

test("selection search works by full name and group fragments without changing the saved IDs", () => {
  const ids = ["a", "b"];
  assert.deepEqual(filterStudents(ids, students, "  ПЕТРОВ  эфбо-02 анна "), ["b"]);
  assert.deepEqual(filterStudents(ids, students, "ИваНович"), ["a"]);
  assert.deepEqual(filterStudents(ids, students, "01-24 Анна"), []);
  assert.deepEqual(filterStudents(ids, students, " "), ["a", "b"]);
  assert.deepEqual(ids, ["a", "b"]);
});

test("the largest individual assignment can overlap hundreds of groups without duplicate participants", () => {
  /** @type {Map<string,import("../src/lib/ts/backend/identity").User>} */
  const people = new Map();
  const catalog = new Map();
  for (let i = 0; i < 500; i++) {
    const groupId = "ЭФБО-" + String((i % 50) + 1).padStart(2, "0") + "-" + (20 + Math.floor(i / 50));
    catalog.set(groupId, { groupId, studentCount: 30 });
    for (let j = 0; j < 30; j++) {
      const userId = groupId + "-" + j;
      people.set(userId, {
        userId,
        role: "Student",
        groupId,
        firstName: "Анна",
        middleName: "Борисовна",
        lastName: "Иванова"
      });
    }
  }
  const ids = [...people.keys()];
  const covered = participantSelection([...catalog.keys()], ids, catalog, people);
  assert.equal(covered.total, 15000);
  assert.equal(covered.individuals.size, 0);
  const uncovered = participantSelection([...catalog.keys()].slice(1), ids, catalog, people);
  assert.equal(uncovered.total, 15000);
  assert.equal(uncovered.individuals.size, 30);
  assert.equal(filterStudents(ids, people, "эфбо-01-20 ИВАНОВА").length, 30);
});
