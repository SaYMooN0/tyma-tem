import type { Settings } from "./questions";
import { ApiBackendService } from "../backend-service";
import type { Failure, EmptySuccess } from "../backend-result";
type Schedule = { mode: "Scheduled" | "Manual"; at?: string | null };
export type Assignment = {
  monitoringEnabled: boolean;
  obfuscationEnabled: boolean;
  blockSuspiciousActions: boolean;
  maxAttempts: number | null;
  name: string;
  groupIds: string[];
  studentIds: string[];
  start: Schedule;
  end: Schedule;
};
export type Session = Assignment & {
  sessionId: string;
  testId: string;
  finishedAt?: string | null;
  resultVisibility?: Settings["resultVisibility"];
  startsAt?: string | null;
  endsAt?: string | null;
  revision: number;
  optionsLocked?: boolean;
  status: string;
  navigation?: string | null;
  testName?: string | null;
};
class SessionsService extends ApiBackendService {
  constructor() {
    super("sessions");
  }
  list(f: typeof fetch, token: string, testId?: string | null, signal?: AbortSignal) {
    return this.GET<Failure, { items: Session[] }>(
      f,
      "/sessions" + (testId ? "?testId=" + encodeURIComponent(testId) : ""),
      { token, signal }
    );
  }
  read(f: typeof fetch, token: string, id: string) {
    return this.GET<Failure, Session>(f, "/sessions/" + id, { token });
  }
  create(f: typeof fetch, token: string, input: Assignment & { testId: string }) {
    return this.POST<Failure, Session>(f, "/sessions", input, { token });
  }
  update(f: typeof fetch, token: string, id: string, input: Partial<Assignment>) {
    return this.PATCH<Failure, Session>(f, "/sessions/" + id, input, { token });
  }
  command(f: typeof fetch, token: string, id: string, action: "start" | "finish" | "cancel") {
    return this.POST<Failure, EmptySuccess>(f, `/sessions/${id}/${action}`, undefined, { token });
  }
}
export const ApiSessionsService = new SessionsService();
