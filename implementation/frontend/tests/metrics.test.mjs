import assert from "node:assert/strict";
import { test } from "node:test";
import { canOpen } from "../src/lib/ts/account.ts";
import { summarize, duration, percentage } from "../src/lib/ts/metrics.ts";

const stamp = Date.parse("2026-03-15T12:00:00Z");
const since = stamp - 86400000;
/**
 * @param {number} minutes
 * @param {number | null} baselineMinutes
 * @param {number} bankCount
 * @param {number} questionCount
 */
function publication(minutes, baselineMinutes, bankCount, questionCount, pilot = false) {
  return {
    testVersionId: String(minutes),
    testName: "Тест",
    draftCreatedAt: new Date(stamp - 60000 * minutes).toISOString(),
    assignedAt: new Date(stamp).toISOString(),
    publishedAt: new Date(stamp - 30000).toISOString(),
    baselineMinutes,
    bankCount,
    questionCount,
    pilot
  };
}
/**
 * @param {number} started
 * @param {number} accepted
 */
function session(started, accepted, pilot = false) {
  return {
    sessionId: String(started),
    sessionName: "Семинар",
    closedAt: new Date(stamp).toISOString(),
    started,
    accepted,
    pilot
  };
}

test("metrics are teacher-only, missing samples are not a zero result", () => {
  assert.equal(canOpen("Teacher", "/metrics"), true);
  assert.equal(canOpen("Student", "/metrics"), false);
  const empty = summarize([], [], false, since, stamp);
  assert.equal(duration(empty.median), "Нет данных");
  assert.equal(percentage(empty.reuse.percent), "Нет данных");
  assert.equal(percentage(empty.submissions.percent), "Нет данных");
  assert.equal(empty.change, null);
  const measured = summarize([publication(5, null, 0, 3)], [session(1, 0)], false, since, stamp);
  assert.equal(measured.change, null);
  assert.equal(measured.reuse.percent, 0);
  assert.equal(measured.submissions.percent, 0);
});

test("medians compare matched tests only, ratios use weighted counts; pilot excludes synthetic runs", () => {
  const tests = [
    publication(6, 8, 1, 1, true),
    publication(8, 12, 0, 2, true),
    publication(60, null, 0, 1, true),
    publication(99, 2, 1, 1)
  ];
  const sessions = [session(2, 1, true), session(18, 18, true), session(11, 0)];
  const report = summarize(tests, sessions, true, since, stamp);
  assert.equal(report.median, 8);
  assert.equal(report.baseline, 10);
  assert.equal(report.comparison, 7);
  assert.equal(report.pairs, 2);
  assert.equal(report.change, -30);
  assert.deepEqual(report.reuse, { numerator: 1, denominator: 4, percent: 25 });
  assert.deepEqual(report.submissions, { numerator: 19, denominator: 20, percent: 95 });
  assert.equal(summarize(tests, sessions, false, since, stamp).median, 99);
});

test("publication, assignment and closure belong to their own periods", () => {
  const earlier = new Date(since - 1).toISOString();
  const tests = [
    { ...publication(5, 6, 1, 1), publishedAt: earlier },
    { ...publication(3, 10, 0, 4), assignedAt: null }
  ];
  const report = summarize(tests, [{ ...session(3, 2), closedAt: earlier }], false, since, stamp);
  assert.equal(report.published, 1);
  assert.equal(report.assigned, 1);
  assert.equal(report.median, 5);
  assert.equal(report.reuse.percent, 0);
  assert.equal(report.closed, 0);
});
