import assert from "node:assert/strict";
import { test } from "node:test";
import {
  currentSort,
  matchingDrafts,
  modifiedLabel,
  questionCount,
  sortOptions,
  timeLimit,
  viewUrl
} from "../src/lib/ts/list-view.ts";

test("drafts: question counts use Russian plural forms", () => {
  assert.equal(questionCount(0), "0 вопросов");
  assert.equal(questionCount(1), "1 вопрос");
  assert.equal(questionCount(2), "2 вопроса");
  assert.equal(questionCount(11), "11 вопросов");
  assert.equal(questionCount(14), "14 вопросов");
  assert.equal(questionCount(21), "21 вопрос");
  assert.equal(questionCount(104), "104 вопроса");
});

/** @type {Pick<import("../src/lib/ts/backend/tests-creation").DraftCard, "cover" | "bankQuestionCount" | "variantQuestionCount" | "navigation" | "attemptDurationSeconds">} */
const metadata = {
  cover: { preset: "hills" },
  bankQuestionCount: 10,
  variantQuestionCount: 5,
  navigation: "OnlyForward",
  attemptDurationSeconds: 1200
};
const items = [
  {
    ...metadata,
    draftTestId: "a",
    name: "Тест 10",
    createdAt: "2026-03-04T08:00:00Z",
    updatedAt: "2026-03-03T08:05:00Z"
  },
  {
    ...metadata,
    draftTestId: "b",
    name: "Тест 2",
    createdAt: "2026-03-01T08:00:00Z",
    updatedAt: "2026-03-03T08:10:00Z"
  },
  {
    ...metadata,
    draftTestId: "c",
    name: "Язык C++ %_ &?# [1]",
    createdAt: "2026-03-03T08:00:00Z",
    updatedAt: "2026-03-03T08:00:00Z"
  }
];
/** @param {string} q
 * @param {import("../src/lib/ts/list-view").SortOption} [option]
 */
const ids = (q, option = sortOptions[0]) =>
  matchingDrafts(items, q, option)
    .map((i) => i.draftTestId)
    .join("");

test("drafts: literal case-insensitive title search ignores outer spaces", () => {
  assert.equal(ids("   тЕсТ   "), "ba");
  assert.equal(ids("c++ %_ &?# [1]"), "c");
  assert.equal(ids("   "), "bac");
  assert.equal(ids("2026"), "");
  assert.equal(ids(".*"), "");
});
test("drafts: six sort modes, natural numbers and stable order without mutating API results", () => {
  assert.deepEqual(
    sortOptions.map((option) => ids("", option)),
    ["bac", "cab", "acb", "bca", "bac", "cab"]
  );
  assert.deepEqual(
    items.map((i) => i.draftTestId),
    ["a", "b", "c"]
  );
  const same = items.map((i) => ({ ...items[0], draftTestId: i.draftTestId })).reverse();
  for (const option of sortOptions)
    assert.deepEqual(
      matchingDrafts(same, "", option).map((i) => i.draftTestId),
      ["a", "b", "c"]
    );
});
test("drafts: preserve unrelated URL parameters, recover from invalid sort, remove defaults", () => {
  const base = "https://example.test/drafts?sort=no&view=all";
  assert.equal(currentSort(new URL(base).searchParams).key, "updated-desc");
  const q = "   C++ ? 100% & #  ";
  const next = viewUrl(base, q, sortOptions[3]);
  assert.equal(next.searchParams.get("q"), q);
  assert.equal(currentSort(next.searchParams).key, "created-asc");
  assert.equal(viewUrl(next.href, "", sortOptions[0]).search, "?view=all");
});
test("drafts: relative times and local day boundaries omit seconds", () => {
  const now = new Date(2026, 0, 1, 13, 35, 42);
  assert.equal(modifiedLabel(new Date(2026, 0, 1, 13, 35), now), "Только что");
  assert.equal(modifiedLabel(new Date(2026, 0, 1, 13, 30), now), "5 минут назад");
  assert.equal(modifiedLabel(new Date(2026, 0, 1, 9, 10), now), "Сегодня в 09:10");
  assert.equal(modifiedLabel(new Date(2025, 11, 31, 23, 10), now), "Вчера в 23:10");
  assert.match(modifiedLabel(new Date(2025, 10, 5, 21, 0), now), /5 ноября 2025.*21:00$/);
});
test("drafts: preserve seconds in the limit and distinguish no overall timer", () => {
  assert.deepEqual([null, 42, 1200, 3599, 3600, 3607, 3667, 86399, 86400].map(timeLimit), [
    "Без лимита",
    "42 с",
    "20 мин",
    "59 мин 59 с",
    "1 ч",
    "01:00:07",
    "01:01:07",
    "23:59:59",
    "24 ч"
  ]);
});
