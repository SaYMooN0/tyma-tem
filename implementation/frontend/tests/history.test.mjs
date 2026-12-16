import test from "node:test";
import assert from "node:assert/strict";
import { reviewQuestions, points, sessionLabel } from "../src/lib/components/history/review.ts";

/** @type {import("../src/lib/ts/backend/test-taking.ts").DeliveredQuestion[]} */
const questions = ["a", "b", "c", "d", "e", "f"].map((questionId, index) => ({
  questionId,
  maxScore: 2,
  position: index,
  answer: index === 3 ? null : "ответ",
  answerPresentation: { kind: "FreeInput", items: [], choices: [], categories: [] },
  expectedAnswer: "ответ"
}));

test("Разбор учитывает выставленные баллы по ID, различает ошибку, частичный ответ, пропуск и ручную проверку", () => {
  const review = reviewQuestions(questions, true, { questionScores: { e: null, c: 1.5, b: 0, a: 2, d: 0 } });
  assert.deepEqual(
    review.map((q) => q.status),
    ["correct", "wrong", "partial", "skipped", "manual", "unknown"]
  );
  assert.equal(review[2].score, 1.5);
  assert.equal(points({ score: review[2].score, maxScore: 2 }), "1,5 / 2");
});

test("Пока идёт ручная проверка, эталон не используется для расчёта баллов", () => {
  const [ungraded, manual] = reviewQuestions(questions, true, { questionScores: { b: null } });
  assert.equal(ungraded.status, "unknown");
  assert.equal(ungraded.score, undefined);
  assert.equal(manual.status, "manual");
  assert.equal(reviewQuestions(questions, true, { questionScores: null })[0].status, "unknown");
});

test("Скрытый результат не раскрывает оценки и ход проверки даже при наличии данных", () => {
  const review = reviewQuestions(questions, false, { questionScores: { a: 2, b: 0, c: null, d: 0 } });
  assert.deepEqual(
    review.map((q) => q.status),
    ["unknown", "unknown", "unknown", "skipped", "unknown", "unknown"]
  );
  assert.ok(review.every((q) => q.score === undefined));
});

test("Управляемая попытка сохраняет исходные номера доступных вопросов", () => {
  const [item] = reviewQuestions([questions[5]], true, { questionScores: { a: 2, f: 0 } });
  assert.equal(item.question.position, 5);
  assert.equal(item.status, "wrong");
});

test("Название сессии уточняет название теста без повторов", () => {
  assert.equal(sessionLabel({ testName: "Тест", sessionName: "Тест · практика" }), "практика");
  assert.equal(sessionLabel({ testName: "Тест", sessionName: "Тестирование" }), "Тестирование");
  assert.equal(sessionLabel({ testName: "Тест", sessionName: "Тест" }), "");
});
