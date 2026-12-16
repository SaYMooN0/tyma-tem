import type { Attempt } from "$lib/ts/backend/test-taking";

export type Visits = Record<number, "answered" | "skipped">;
export function rememberAttempt(previous: Visits, attempt: Attempt) {
  const next = { ...previous };
  // The server omits earlier questions in restricted modes, even when they have saved answers.
  if (attempt.answeredPositions) {
    if (attempt.navigation !== "FreeNavigation") {
      for (let i = 0; i < attempt.currentPosition; i++) next[i] = "skipped";
    }
    for (const index of attempt.answeredPositions) next[index] = "answered";
  }
  for (const question of attempt.questions) {
    if (question.answer != null) next[question.position] = "answered";
    else if (question.position === attempt.currentPosition) next[question.position] = "skipped";
  }
  return next;
}

export function progressSteps(attempt: Attempt, visits: Visits) {
  return Array.from({ length: attempt.questionCount }, (_, index) => {
    const current = index === attempt.currentPosition;
    const available = !current && attempt.navigation === "FreeNavigation";
    const answered = visits[index] === "answered";
    const skipped = !current && visits[index] === "skipped";
    const state = [
      current ? "текущий" : "",
      answered ? "есть ответ" : skipped ? "пропущен" : "",
      !available && !current ? "переход недоступен" : ""
    ]
      .filter(Boolean)
      .join(", ");
    return { current, available, answered, skipped, label: "Вопрос " + (index + 1) + (state ? ", " + state : "") };
  });
}
