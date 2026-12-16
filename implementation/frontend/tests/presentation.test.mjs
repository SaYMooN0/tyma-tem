import assert from "node:assert/strict";
import test from "node:test";
import { questionPhase, sessionActions } from "../src/lib/components/session/presentation.ts";

test("Проведение разделяет подготовку, запуск прохождения, отмену и завершение", () => {
  for (const managed of [false, true]) {
    assert.equal(sessionActions("Open", managed, true).canStart, true);
    assert.equal(sessionActions("Scheduled", managed, false).canStart, false);
    assert.equal(sessionActions("Preparing", managed, true).canCancel, true);
    assert.equal(sessionActions("Ready", managed, true).canLaunch, managed);
    for (const state of ["Running", "Paused", "Ready"]) {
      const actions = sessionActions(state, managed, true);
      assert.equal(actions.canFinish, true);
      assert.equal(actions.canCancel, false);
      assert.equal(actions.canStart, false);
    }
    for (const state of ["Closing", "Finished", "Cancelled", "FinishRequested"]) {
      assert.equal(Object.values(sessionActions(state, managed, true)).some(Boolean), false);
    }
  }
});

test("Пауза, истечение таймера и разбор имеют приоритет над флагом приёма", () => {
  const question = { answerRevealed: false, paused: false, acceptingAnswers: true };
  assert.equal(questionPhase(question), "open");
  assert.equal(questionPhase({ ...question, acceptingAnswers: false }, 2), "closed");
  assert.equal(questionPhase({ ...question, paused: true, acceptingAnswers: false }, 2), "paused");
  assert.equal(questionPhase(question, 0), "expired");
  assert.equal(questionPhase({ ...question, answerRevealed: true }, 0), "review");
});
