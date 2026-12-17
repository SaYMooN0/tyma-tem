import { ApiBackendService } from "../backend-service";
import type { Failure } from "../backend-result";
import type { Grade } from "./results";
import type { Body, Answer, Presentation, Rule } from "./questions";
export type Grading = {
  attemptId: string;
  sessionId: string;
  studentId: string;
  attemptNumber: number;
  revision: number;
  questions: (Body & {
    questionId: string;
    studentAnswer?: Answer | null;
    explanation?: string | null;
    expectedAnswer?: Answer | null;
    answerPresentation: Presentation;
    rule: Rule;
    maxScore: number;
    score?: number | null;
    scoreSource?: "Manual" | "Automatic" | null;
  })[];
  grade?: Grade | null;
};
class GradingService extends ApiBackendService {
  constructor() {
    super("grading");
  }
  read(f: typeof fetch, token: string, id: string, signal?: AbortSignal) {
    return this.GET<Failure, Grading>(f, `/attempts/${id}/grading`, { token, signal });
  }
  save(
    f: typeof fetch,
    token: string,
    id: string,
    revision: number,
    questionGrades: { questionId: string; score: number }[]
  ) {
    return this.PUT<Failure, Grading>(
      f,
      `/attempts/${id}/grades`,
      { revision, questionGrades },
      { token, signal: AbortSignal.timeout(20000) }
    );
  }
}
export const ApiGradingService = new GradingService();
