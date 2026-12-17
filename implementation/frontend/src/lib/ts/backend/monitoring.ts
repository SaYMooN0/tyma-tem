import type { EventRow, EventInput } from "$lib/monitoring/events";
import { ApiBackendService } from "../backend-service";
import type { Failure } from "../backend-result";
type Presence = { pageInstanceId: string; sequence: number; visible: boolean; focused: boolean };
export type AttemptLog = {
  sessionId: string;
  events: EventRow[];
  state: string;
  startedAt?: string;
  finishedAt?: string;
  nextOffset?: number | null;
  intervals: { from: number; to: number; kind: "active" | "away" | "unknown"; open: boolean }[];
  awayMs: number;
  unknownMs: number;
  durationMs: number;
  lastPresenceAt?: string;
  observedAt: string;
};
class MonitoringService extends ApiBackendService {
  constructor() {
    super("monitoring");
  }
  append(f: typeof fetch, token: string, id: string, events: EventInput[]) {
    return this.POST<Failure, { acknowledgedEventIds: string[] }>(
      f,
      `/attempts/${id}/monitoring-events`,
      { events },
      { token, signal: AbortSignal.timeout(4500) }
    );
  }
  sample(f: typeof fetch, token: string, id: string, value: Presence, signal: AbortSignal) {
    return this.POST<Failure, { receivedAt: string }>(f, `/attempts/${id}/presence`, value, { token, signal });
  }
  attempt(f: typeof fetch, token: string, id: string, offset: number, signal: AbortSignal) {
    return this.GET<Failure, AttemptLog>(f, `/attempts/${id}/monitoring-events?offset=${offset}&limit=500`, {
      token,
      signal
    });
  }
  session(f: typeof fetch, token: string, id: string, offset: number, signal: AbortSignal, cursor = "") {
    return this.GET<Failure, { items: EventRow[]; nextOffset?: number | null; delta?: boolean }>(
      f,
      `/sessions/${id}/monitoring-events?offset=${offset}&limit=500` + cursor,
      { token, signal }
    );
  }
}
export const ApiMonitoringService = new MonitoringService();
