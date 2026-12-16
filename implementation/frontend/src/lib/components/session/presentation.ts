import type { Runtime } from "$lib/ts/backend/test-taking";

type Run = NonNullable<Runtime["run"]>;
export function questionPhase(run: Pick<Run, "answerRevealed" | "paused" | "acceptingAnswers">, remaining?: number) {
  if (run.answerRevealed) return "review";
  if (run.paused) return "paused";
  if (remaining === 0) return "expired";
  return run.acceptingAnswers ? "open" : "closed";
}

export const phaseLabels = {
  review: "Разбор ответа",
  paused: "Приём приостановлен",
  expired: "Время вышло",
  open: "Приём ответов открыт",
  closed: "Приём ответов закрыт"
};

export function sessionActions(status: string, managed: boolean, manual: boolean) {
  const planned = status === "Scheduled" || status === "Open";
  return {
    planned,
    canStart: planned && manual,
    canLaunch: status === "Ready" && managed,
    canCancel: planned || status === "Preparing",
    canFinish: status === "Running" || status === "Paused" || status === "Ready"
  };
}
