import { ApiMonitoringService as api, type AttemptLog } from "$lib/ts/backend/monitoring";
import { LiveList } from "$lib/ts/live-list.svelte";
import type { EventRow } from "./events";
import { ApiBackendService } from "$lib/ts/backend-service";
import { ApiResultsService } from "$lib/ts/backend/results";
import type { Failure } from "$lib/ts/backend-result";
import type { Step } from "./timeline";

class TimelineService extends ApiBackendService {
  constructor() {
    super("test-taking");
  }
  read(token: string, session: string, attempt: string | undefined, signal: AbortSignal, previous: Step[]) {
    const params = new URLSearchParams();
    if (attempt) params.set("attemptId", attempt);
    if (previous.length) {
      params.set("after", previous[previous.length - 1].at);
      params.set("known", String(previous.length));
    }
    return this.GET<Failure, { items: Step[]; delta?: boolean }>(
      fetch,
      "/sessions/" + session + "/timeline?" + params,
      { token, signal }
    );
  }
}
const timeline = new TimelineService();

export class JournalState {
  log = $state.raw<AttemptLog>();
  events = new LiveList<EventRow>((signal) => this.#read(signal), 9000);
  #steps: Step[] = [];
  #signals: EventRow[] = [];
  steps = new LiveList<Step>(async (signal) => {
    const result = await timeline.read(this.#token, this.#sessionId, this.#attemptId, signal, this.#steps);
    if (!result.isOk) return result;
    if (!signal.aborted) {
      if (!result.delta) this.#steps = result.items;
      else if (result.items.length) this.#steps = this.#steps.concat(result.items);
    }
    return { isOk: true, items: this.#steps };
  }, 6000);
  roster = new LiveList<string>(async (signal) => {
    const response = await ApiResultsService.sheet(fetch, this.#token, this.#sessionId, signal);
    return response.isOk ? { isOk: true, items: response.participants.map((p) => p.studentId) } : response;
  }, 30000);
  #sessionId: string;
  #attemptId?: string;
  #token: string;
  constructor(token: string, sessionId: string, attemptId?: string) {
    this.#token = token;
    this.#sessionId = sessionId;
    this.#attemptId = attemptId;
  }
  start(monitoring: boolean) {
    const cleanup = [this.steps.start()];
    if (!this.#attemptId) cleanup.push(this.roster.start());
    if (monitoring) cleanup.push(this.events.start());
    return () => cleanup.forEach((stop) => stop());
  }
  async #read(signal: AbortSignal) {
    let offset: number | null | undefined = 0;
    const collected = new Map<string, EventRow>();
    let next: AttemptLog | undefined;
    const latest = this.#signals.reduce((a, b) => (a.receivedAt > b.receivedAt ? a : b), this.#signals[0]);
    let cursor = latest ? "&after=" + encodeURIComponent(latest.receivedAt) + "&known=" + this.#signals.length : "";
    while (offset != null && !signal.aborted) {
      const response: Awaited<ReturnType<typeof api.session> | ReturnType<typeof api.attempt>> = this.#attemptId
        ? await api.attempt(fetch, this.#token, this.#attemptId, offset, signal)
        : await api.session(fetch, this.#token, this.#sessionId, offset, signal, cursor);
      if (!response.isOk) {
        if (response.errKey.endsWith("NotFound")) return { isOk: true as const, items: [] };
        return response;
      }
      if ("events" in response) {
        if (response.sessionId !== this.#sessionId)
          return { isOk: false as const, errKey: "SessionMismatch", message: "Попытка относится к другой сессии." };
        next = response;
      }
      if ("items" in response && cursor) {
        if (!response.delta) {
          if (offset > 0) {
            cursor = "";
            offset = 0;
            collected.clear();
            continue;
          }
          cursor = "";
        } else if (offset === 0) {
          for (const row of this.#signals) collected.set(row.eventId, row);
        }
      }
      for (const row of "events" in response ? response.events : response.items) collected.set(row.eventId, row);
      offset = response.nextOffset;
    }
    const items = Array.from(collected.values());
    if (!signal.aborted) {
      this.log = next;
      if (!this.#attemptId) this.#signals = items;
    }
    return { isOk: true as const, items };
  }
}
