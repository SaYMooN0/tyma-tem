import type { Runtime } from "$lib/ts/backend/test-taking";
export type Participant = NonNullable<Runtime["participants"]>[number];

export const filters = [
  { key: "assigned", label: "Назначено" },
  { key: "connected", label: "Подключилось" },
  { key: "active", label: "Проходит тестирование" },
  { key: "finished", label: "Завершило" }
] as const;
export type Filter = (typeof filters)[number]["key"];

export function matches(row: Participant, filter: Filter, closed: boolean) {
  switch (filter) {
    case "assigned":
      return row.eligible;
    case "connected":
      return !closed && row.eligible && row.connected;
    case "active":
      return !!row.attemptId;
    case "finished":
      return !row.attemptId && row.submittedAttempts > 0;
  }
}
export function activity(row: Participant, closed: boolean) {
  if (row.attemptId) return "Проходит тест";
  if (row.submittedAttempts) return "Завершил";
  if (closed) return "Не приступал";
  if (row.connected) return "Ожидает";
  return "Не приступал";
}

export function conditions(attempts: number | null) {
  if (attempts == null) return "Без ограничения попыток";
  const last = attempts % 10,
    teens = attempts % 100 >= 11 && attempts % 100 <= 14;
  return attempts + (!teens && last === 1 ? " попытка" : !teens && last >= 2 && last <= 4 ? " попытки" : " попыток");
}
