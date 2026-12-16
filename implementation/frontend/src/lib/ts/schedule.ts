import type { Session } from "./backend/sessions";
export const labels: Record<string, string> = {
  Open: "Назначена",
  Scheduled: "По расписанию",
  Preparing: "Подготовка",
  Ready: "Готова",
  Running: "Идёт",
  Paused: "Пауза",
  Finished: "Завершена",
  Cancelled: "Отменена",
  Closing: "Завершается",
  FinishRequested: "Завершается"
};
export function sessionGroup(item: Session) {
  if (["Finished", "Cancelled", "Closing", "FinishRequested"].includes(item.status)) return "past";
  return item.status === "Open" || item.status === "Scheduled" ? "planned" : "live";
}
export const modes: Record<string, string> = {
  SharedAndControlled: "С преподавателем",
  FreeNavigation: "Свободная навигация",
  OnlyForward: "Только вперёд"
};

import { ApiTestTakingService, type Runtime } from "./backend/test-taking";
export type ScheduleItem = Session & { runtime?: Runtime };
export async function scheduleItems(f: typeof fetch, token: string, items: Session[]): Promise<ScheduleItem[]> {
  const result: ScheduleItem[] = items.slice();
  let index = 0;
  async function next() {
    while (index < items.length) {
      const i = index++;
      const session = items[i];
      if (sessionGroup(session) === "past") continue;
      const runtime = await ApiTestTakingService.runtime(f, token, session.sessionId, AbortSignal.timeout(4500));
      if (runtime.isOk) result[i] = { ...session, status: runtime.status, runtime };
    }
  }
  await Promise.all(Array.from({ length: Math.min(items.length, 4) }, next));
  return result;
}
