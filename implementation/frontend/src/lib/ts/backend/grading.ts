import { ApiBackendService } from "../backend-service";
import type { Failure } from "../backend-result";
import type { Grade } from "./results";
import type { Body, Answer, Presentation, Rule } from "./questions";
export type Grading = {
  attemptId: string;
  sessionId: string;
  studentId: string;
  attemptNumber: number;
  questions: (Body & {
    questionId: string;
    studentAnswer?: Answer | null;
    expectedAnswer?: Answer | null;
    answerPresentation: Presentation;
    rule: Rule;
    maxScore: number;
    score?: number | null;
  })[];
  grade?: Grade | null;
};
class GradingService extends ApiBackendService {
  constructor() {
    super("grading");
  }
  read(f: typeof fetch, token: string, id: string) {
    return this.GET<Failure, Grading>(f, `/attempts/${id}/grading`, { token });
  }
  save(f: typeof fetch, token: string, id: string, questionGrades: { questionId: string; score: number }[]) {
    return this.PUT<Failure, Grading>(f, `/attempts/${id}/grades`, { questionGrades }, { token });
  }
}
export const ApiGradingService = new GradingService();
