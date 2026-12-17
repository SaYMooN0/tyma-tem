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
import { ApiSessionsService } from "./backend/sessions";
import type { Identity } from "./backend/identity";

export type ScheduleItem = Session & { runtime?: Runtime; attempts?: number; unavailable?: boolean };

export async function readSchedule(account: Identity, testId: string | null, signal: AbortSignal) {
  const { token, user } = account;
  const [list, activity] = await Promise.all([
    ApiSessionsService.list(fetch, token, testId, signal),
    user.role === "Teacher" ? ApiTestTakingService.activity(fetch, token, testId ?? undefined, signal) : null
  ]);
  if (!list.isOk) return list;
  const items: ScheduleItem[] = list.items;
  if (activity) {
    if (!activity.isOk) return activity;
    const byId = new Map(activity.items.map((row) => [row.sessionId, row]));
    for (const item of items) {
      const row = byId.get(item.sessionId);
      if (row && sessionGroup(item) !== "past") item.status = row.status;
      item.attempts = row?.attempts ?? 0;
    }
  } else {
    // Только начавшиеся сессии имеют данные о попытках конкретного студента.
    const active = items.filter((item) => sessionGroup(item) !== "past" && item.optionsLocked !== false);
    let next = 0;
    async function readRuntime() {
      while (!signal.aborted && next < active.length) {
        const item = active[next++];
        const response = await ApiTestTakingService.runtime(
          fetch,
          token,
          item.sessionId,
          AbortSignal.any([signal, AbortSignal.timeout(4500)])
        );
        if (response.isOk) {
          item.runtime = response;
          item.status = response.status;
        } else item.unavailable = true;
      }
    }
    await Promise.all(Array.from({ length: Math.min(active.length, 4) }, readRuntime));
  }
  return { isOk: true as const, items };
}
