import type { StudentResult, Grade } from "$lib/ts/backend/results";
import type { DeliveredQuestion } from "$lib/ts/backend/test-taking";

type AttemptSummary = Pick<StudentResult["attempts"][number], "questionScores">;
type Title = Pick<StudentResult, "testName" | "sessionName">;

export function resultTitle(row: Title) {
  return row.testName || row.sessionName || "Тест";
}

export function sessionLabel(row: Title) {
  const name = row.sessionName;
  if (!name || !row.testName || name === row.testName) return "";
  const prefix = row.testName + " · ";
  return name.startsWith(prefix) ? name.slice(prefix.length) : name;
}

export const statuses: Record<string, string> = {
  Pending: "На проверке",
  Graded: "Проверено",
  NotTaken: "Не пройдено",
  Submitted: "Сдано"
};

const number = new Intl.NumberFormat("ru", { maximumFractionDigits: 10 });
export function points(grade: Pick<Grade, "score" | "maxScore">) {
  return number.format(grade.score) + " / " + number.format(grade.maxScore);
}

export const outcomes = {
  correct: "Верно",
  wrong: "Ошибка",
  partial: "Частично верно",
  skipped: "Пропуск",
  manual: "Ручная проверка",
  unknown: "Без оценки"
};

export type Outcome = keyof typeof outcomes;

function outcome(question: DeliveredQuestion, score?: number | null): Outcome {
  if (question.answer == null) return "skipped";
  if (score === null) return "manual";
  if (score === undefined) return "unknown";
  if (score >= question.maxScore) return "correct";
  return score > 0 ? "partial" : "wrong";
}

export function reviewQuestions(questions: DeliveredQuestion[], visible: boolean, attempt?: AttemptSummary) {
  const scores = visible ? attempt?.questionScores : null;
  return questions.map((question) => {
    const score = scores?.[question.questionId];
    return { question, score, status: outcome(question, score) };
  });
}
