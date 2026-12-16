import { ApiMonitoringService as api, type AttemptLog } from "$lib/ts/backend/monitoring";
import { LiveList } from "$lib/ts/live-list.svelte";
import type { EventRow } from "./events";
export class JournalState {
  log = $state.raw<AttemptLog>();
  events = new LiveList<EventRow>((signal) => this.#read(signal), 1800);
  #sessionId: string;
  #attemptId?: string;
  #token: string;
  constructor(token: string, sessionId: string, attemptId?: string) {
    this.#token = token;
    this.#sessionId = sessionId;
    this.#attemptId = attemptId;
  }
  async #read(signal: AbortSignal) {
    let offset: number | null | undefined = 0;
    const collected = new Map<string, EventRow>();
    let next: AttemptLog | undefined;
    while (offset != null && !signal.aborted) {
      const response: Awaited<ReturnType<typeof api.session> | ReturnType<typeof api.attempt>> = this.#attemptId
        ? await api.attempt(fetch, this.#token, this.#attemptId, offset, signal)
        : await api.session(fetch, this.#token, this.#sessionId, offset, signal);
      if (!response.isOk) return response;
      if ("events" in response) {
        if (response.sessionId !== this.#sessionId)
          return { isOk: false as const, errKey: "SessionMismatch", message: "Попытка относится к другой сессии." };
        next = response;
      }
      for (const row of "events" in response ? response.events : response.items) collected.set(row.eventId, row);
      offset = response.nextOffset;
    }
    if (!signal.aborted) this.log = next;
    return { isOk: true as const, items: Array.from(collected.values()) };
  }
}
