import assert from "node:assert/strict";
import { test } from "node:test";
import { defaultContent } from "../src/lib/ts/backend/questions.ts";
import {
  afterSave,
  copyMain,
  fieldMessages,
  changeCount,
  changedFields,
  displayDuration,
  durationError,
  formErrors,
  fromContent,
  localDate,
  mainPayload,
  sameCover
} from "../src/lib/components/draft/main-form.ts";

const initial = defaultContent({ name: "Алгоритмы", cover: { preset: "waves" } });
const cover = { preset: /** @type {const} */ ("waves") };

test("the timer counts once and survives toggles, including saving while inactive", () => {
  const saved = fromContent(initial);
  const draft = structuredClone(saved);
  draft.duration.hours = "1";
  draft.duration.minutes = "30";
  assert.equal(displayDuration(draft), "1 ч 30 мин");
  assert.deepEqual(changedFields(saved, draft), ["duration"]);
  draft.duration.enabled = false;
  assert.equal(displayDuration(draft), "Без ограничения");
  assert.deepEqual(changedFields(saved, draft), ["duration"]);
  const payload = mainPayload(draft, cover);
  assert.equal(payload.settings.attemptDurationSeconds, null);
  assert.ok(!("questionOrder" in payload.settings));
  assert.ok(!("questions" in payload));
  const content = { ...initial, settings: { ...initial.settings, ...payload.settings } };
  const baseline = fromContent(content);
  const editing = fromContent(content, draft);
  assert.deepEqual(changedFields(baseline, editing), []);
  editing.duration.enabled = true;
  assert.equal(mainPayload(editing, cover).settings.attemptDurationSeconds, 5400);
  assert.deepEqual(changedFields(baseline, editing), ["duration"]);
  editing.duration = structuredClone(baseline.duration);
  assert.deepEqual(changedFields(baseline, editing), []);
});

test("teacher-controlled timing is dormant and a later independent limit can be reverted", () => {
  const saved = fromContent(initial);
  const draft = structuredClone(saved);
  draft.duration.minutes = "47";
  draft.navigation = "SharedAndControlled";
  assert.deepEqual(changedFields(saved, draft), ["navigation"]);
  const payload = mainPayload(draft, cover);
  assert.equal(payload.settings.attemptDurationSeconds, null);
  const content = { ...initial, settings: { ...initial.settings, ...payload.settings } };
  const baseline = fromContent(content);
  const editing = fromContent(content, draft);
  editing.navigation = "FreeNavigation";
  assert.equal(displayDuration(editing), "47 мин");
  assert.deepEqual(changedFields(baseline, editing), ["navigation", "duration"]);
  editing.duration = structuredClone(baseline.duration);
  assert.deepEqual(changedFields(baseline, editing), ["navigation"]);
});

test("inactive dates are local, active dates are required and grouped with their mode", () => {
  const saved = fromContent(initial);
  const draft = structuredClone(saved);
  draft.resultVisibility.mode = "VisibleAfterDate";
  draft.correctAnswersVisibility.mode = "AfterDate";
  assert.deepEqual(Object.keys(formErrors(draft)), ["resultVisibility", "correctAnswersVisibility"]);
  draft.resultVisibility.at = "2027-01-21T11:15:00Z";
  assert.deepEqual(Object.keys(formErrors(draft)), ["correctAnswersVisibility"]);
  draft.correctAnswersVisibility.at = "2027-01-23T12:15:00Z";
  assert.deepEqual(formErrors(draft), {});
  assert.deepEqual(changedFields(saved, draft), ["resultVisibility", "correctAnswersVisibility"]);
  draft.resultVisibility.mode = "Visible";
  draft.correctAnswersVisibility.mode = "Never";
  assert.deepEqual(changedFields(saved, draft), []);
  const payload = mainPayload(draft, cover);
  assert.equal(payload.settings.resultVisibility.at, null);
  assert.equal(payload.settings.correctAnswersVisibility.at, null);
  const restored = fromContent({ ...initial, settings: { ...initial.settings, ...payload.settings } }, draft);
  assert.equal(restored.correctAnswersVisibility.at, draft.correctAnswersVisibility.at);
  assert.equal(restored.resultVisibility.at, draft.resultVisibility.at);
  assert.equal(localDate(restored.resultVisibility.at), localDate("2027-01-21T14:15:00+03:00"));
});

test("ordinary edits preserve second precision and reject invalid active times", () => {
  const draft = fromContent({ ...initial, settings: { ...initial.settings, attemptDurationSeconds: 95 } });
  assert.equal(mainPayload(draft, cover).settings.attemptDurationSeconds, 95);
  assert.equal(displayDuration(draft), "1 мин 35 с");
  for (const [hours, minutes, part] of [
    ["0", "0", "minutes"],
    ["24", "01", "minutes"],
    ["1", "60", "minutes"],
    ["25", "0", "hours"]
  ]) {
    draft.duration = { enabled: true, hours, minutes, remainder: 0 };
    assert.ok(formErrors(draft).duration);
    assert.equal(durationError(draft)?.part, part);
    draft.duration.enabled = false;
    assert.deepEqual(formErrors(draft), {});
  }
  draft.duration = { enabled: true, hours: "24", minutes: "00", remainder: 0 };
  assert.deepEqual(formErrors(draft), {});
  assert.equal(mainPayload(draft, cover).settings.attemptDurationSeconds, 86400);
});

test("typing 60 minutes over a one-hour limit keeps the invalid change visible", () => {
  const saved = fromContent({ ...initial, settings: { ...initial.settings, attemptDurationSeconds: 3600 } });
  const draft = structuredClone(saved);
  draft.duration.hours = "";
  draft.duration.minutes = "60";
  assert.deepEqual(changedFields(saved, draft), ["duration"]);
  assert.equal(durationError(draft)?.part, "minutes");
  draft.duration.minutes = "59";
  assert.deepEqual(formErrors(draft), {});
  assert.equal(mainPayload(draft, cover).settings.attemptDurationSeconds, 3540);
});

test("cover identity, normalized names and Russian change counts", () => {
  const saved = fromContent(initial);
  const draft = fromContent(initial);
  draft.name = " Алгоритмы ";
  draft.cover = { preset: "waves", file: null };
  assert.deepEqual(changedFields(saved, draft), []);
  const file = new File(["data"], "cover.png");
  draft.cover = file;
  assert.deepEqual(changedFields(saved, draft), ["cover"]);
  assert.ok(sameCover(file, file));
  assert.ok(!sameCover(file, new File(["data"], "cover.png")));
  assert.equal(changeCount(1), "1 несохранённое изменение");
  assert.equal(changeCount(3), "3 несохранённых изменения");
  assert.equal(changeCount(7), "7 несохранённых изменений");
  assert.equal(changeCount(11), "11 несохранённых изменений");
  assert.equal(changeCount(21), "21 несохранённое изменение");
});

test("an acknowledged save preserves later edits, including a replacement file and a hidden date", () => {
  const current = fromContent(initial);
  current.cover = new File(["1"], "one.png");
  const submitted = copyMain(current);
  assert.equal(submitted.cover, current.cover);
  current.cover = new File(["2"], "two.png");
  current.name = "Новые правки";
  current.duration.minutes = "33";
  current.resultVisibility.at = "2027-01-02T03:04:00Z";
  const updated = afterSave(initial, submitted, current);
  assert.equal(updated.cover, current.cover);
  assert.equal(updated.name, current.name);
  assert.equal(updated.duration.minutes, "33");
  assert.notEqual(updated.duration.minutes, submitted.duration.minutes);
  assert.equal(updated.resultVisibility.at, current.resultVisibility.at);
  assert.equal(submitted.resultVisibility.at, undefined);
});

test("validation refers to the submitted settings, not subsequent edits", () => {
  const form = fromContent(initial);
  const submitted = copyMain(form);
  const fields = {
    "settings.attemptDurationSeconds": ["Проверьте время"],
    "settings.resultVisibility.at": ["Проверьте дату"],
    "cover.file": ["Обложка не найдена"]
  };
  assert.deepEqual(fieldMessages(fields, submitted, form), {
    duration: "Проверьте время",
    resultVisibility: "Проверьте дату",
    cover: "Обложка не найдена"
  });
  form.navigation = "SharedAndControlled";
  form.resultVisibility.at = "2027-01-02T03:04:00Z";
  assert.deepEqual(fieldMessages(fields, submitted, form), { cover: "Обложка не найдена" });
});
