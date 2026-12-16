import { observeActions } from "./monitoring/observe";
import { eventInput, type EventData, type EventInput } from "./monitoring/events";
import { ApiMonitoringService as api } from "./ts/backend/monitoring";
import type { Attempt } from "./ts/backend/test-taking";
import { readIdentity } from "./ts/account";
export function monitor(
  { attemptId, startedAt }: Pick<Attempt, "attemptId" | "startedAt">,
  getToken: () => string | null | undefined,
  question: () => string | undefined,
  notify: (message: string) => void,
  serverNow: () => number,
  deliveryOnly = false
) {
  const user = readIdentity()?.user.userId;
  const pageInstanceId = crypto.randomUUID();
  const prefix = "tthack.signals." + user + "." + attemptId + ".";
  const controller = new AbortController();
  const { signal } = controller;
  const queue = new Map<string, EventInput>();
  let deliverUntil = 0,
    oversized = false;
  let sequence = 0,
    sampleSequence = 0,
    sending = false,
    storageFailed = false;
  let retry: number | undefined,
    delay = 500;
  function recover() {
    try {
      for (let index = 0; index < localStorage.length; index++) {
        const key = localStorage.key(index);
        if (!key?.startsWith(prefix)) continue;
        const saved: unknown = JSON.parse(localStorage.getItem(key) ?? "null");
        if (
          saved &&
          typeof saved === "object" &&
          "eventId" in saved &&
          typeof saved.eventId === "string" &&
          key === prefix + saved.eventId &&
          "signal" in saved &&
          saved.signal &&
          "questionId" in saved &&
          typeof saved.questionId === "string"
        )
          queue.set(saved.eventId, saved as EventInput);
      }
    } catch {
      storageFailed = true;
    }
  }
  function remove(id: string) {
    queue.delete(id);
    try {
      localStorage.removeItem(prefix + id);
    } catch {
      storageFailed = true;
    }
  }
  async function flush() {
    const token = getToken();
    if (!user || !token || sending || !queue.size) return;
    sending = true;
    try {
      for (const [id, event] of queue) {
        if (new Blob([JSON.stringify({ events: [event] })]).size > 512 * 1024) {
          oversized = true;
          remove(id);
          continue;
        }
        const result = await api.append(fetch, token, attemptId, [event]);
        if (!result.isOk || !result.acknowledgedEventIds.includes(id)) {
          if (
            !result.isOk &&
            [
              "PayloadTooLarge",
              "OutsideAttempt",
              "ValidationFailed",
              "SignalConflict",
              "InvalidMonitoringScope",
              "InvalidRequest"
            ].includes(result.errKey)
          ) {
            if (result.errKey === "PayloadTooLarge") oversized = true;
            remove(id);
            continue;
          }
          notify("События ожидают отправки. Повторим автоматически.");
          clearTimeout(retry);
          if (!signal.aborted || performance.now() + delay < deliverUntil) retry = window.setTimeout(flush, delay);
          delay = Math.min(8000, delay * 2);
          return;
        }
        remove(id);
      }
      delay = 500;
      notify(
        oversized
          ? "Событие больше 512 КиБ пропущено. Сохранение ответа доступно."
          : storageFailed
            ? "Локальное сохранение журнала недоступно."
            : ""
      );
    } finally {
      sending = false;
    }
  }
  function emit(data: EventData) {
    const questionId = question();
    if (!questionId || !user || signal.aborted) return;
    const event = eventInput(data, questionId, pageInstanceId, ++sequence, serverNow(), startedAt);
    queue.set(event.eventId, event);
    try {
      localStorage.setItem(prefix + event.eventId, JSON.stringify(event));
    } catch {
      storageFailed = true;
    }
    void flush();
  }
  function presence() {
    const token = getToken();
    if (!token || signal.aborted) return;
    void api.sample(
      fetch,
      token,
      attemptId,
      { pageInstanceId, sequence: ++sampleSequence, visible: !document.hidden, focused: document.hasFocus() },
      AbortSignal.any([signal, AbortSignal.timeout(4500)])
    );
  }
  recover();
  let timer: number | undefined;
  if (!deliveryOnly) {
    observeActions(signal, emit);
    for (const type of ["focus", "blur", "online"]) window.addEventListener(type, presence, { signal });
    document.addEventListener("visibilitychange", presence, { signal });
    window.addEventListener("online", flush, { signal });
    window.addEventListener("pagehide", flush, { signal });
    timer = window.setInterval(presence, 4000);
    const navigation = performance.getEntriesByType("navigation")[0];
    if (navigation instanceof PerformanceNavigationTiming && navigation.type === "reload")
      emit({ type: "page_reloaded", payload: { navigationType: "reload" } });
    presence();
  }
  void flush();
  return {
    flush,
    stop(finished = false) {
      if (finished) {
        deliverUntil = performance.now() + 15000;
        delay = 500;
      }
      controller.abort();
      clearTimeout(retry);
      clearInterval(timer);
      void flush();
    }
  };
}
