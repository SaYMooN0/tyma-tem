import { ApiBackendService } from "../backend-service";
import type { Failure, EmptySuccess } from "../backend-result";
export type Grade = { version: number; score: number; maxScore: number };
type AttemptResult = {
  questionScores?: Record<string, number | null> | null;
  attemptId: string;
  attemptNumber?: number | null;
  finishedAt?: string | null;
  status: string;
  grade?: Grade | null;
};
type Participant = {
  studentId: string;
  groupId?: string | null;
  submittedAttemptCount: number;
  status: string;
  attempts: AttemptResult[];
  selectedAttemptId?: string | null;
  grade?: Grade | null;
  overridden: boolean;
};
type ResultSession = {
  sessionId: string;
  sessionName?: string | null;
  testId?: string | null;
  testName?: string | null;
  startsAt?: string | null;
  endsAt?: string | null;
  cancelledAt?: string | null;
  finishedAt?: string | null;
};
export type Results = ResultSession & { finalized: boolean; participants: Participant[] };
export type StudentResult = ResultSession & Participant & { resultsVisible: boolean };
class ResultsService extends ApiBackendService {
  constructor() {
    super("results");
  }
  sheet(f: typeof fetch, token: string, id: string, signal?: AbortSignal) {
    return this.GET<Failure, Results>(f, `/sessions/${id}/results`, { token, signal });
  }
  history(f: typeof fetch, token: string, signal?: AbortSignal) {
    return this.GET<Failure, { items: StudentResult[] }>(f, "/me/results", { token, signal });
  }
  select(f: typeof fetch, token: string, id: string, studentId: string, attemptId: string) {
    return this.PUT<Failure, EmptySuccess>(
      f,
      `/sessions/${id}/results/${studentId}/selected-attempt`,
      { attemptId },
      { token }
    );
  }
}
export const ApiResultsService = new ResultsService();
