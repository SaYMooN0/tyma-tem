import { ApiBackendService } from "../backend-service";
import type { Failure, EmptySuccess } from "../backend-result";
import type { TestContent, Question, Navigation, Order, Cover } from "./questions";
export type TestCard = {
  testId: string;
  authorId: string;
  name: string;
  archived: boolean;
  archivedAt?: string | null;
  cover: Cover | null;
  bankQuestionCount: number;
  variantQuestionCount: number;
  publishedAt: string;
  navigation: Navigation;
  attemptDurationSeconds?: number | null;
  allowAnswerEditing: boolean;
  questionOrder: Order;
};
export type BankItem = { testId: string; testName: string; question: Question };
class TestsStorageService extends ApiBackendService {
  constructor() {
    super("tests-storage");
  }
  list(f: typeof fetch, token: string, archived = false, signal?: AbortSignal) {
    return this.GET<Failure, { items: TestCard[] }>(f, "/tests?archived=" + archived, { token, signal });
  }
  read(f: typeof fetch, token: string, id: string) {
    return this.GET<Failure, { content: TestContent; archived: boolean; publishedAt: string; authorId: string }>(
      f,
      "/tests/" + id,
      {
        token
      }
    );
  }
  bank(f: typeof fetch, token: string) {
    return this.GET<Failure, { items: BankItem[] }>(f, "/question-bank", { token });
  }
  delete(f: typeof fetch, token: string, id: string) {
    return this.DELETE<Failure, EmptySuccess>(f, "/tests/" + id, { token });
  }
  archive(f: typeof fetch, token: string, id: string, archived: boolean) {
    return this.PUT<Failure, EmptySuccess>(f, `/tests/${id}/archived`, { archived }, { token });
  }
}
export const ApiTestsStorageService = new TestsStorageService();
