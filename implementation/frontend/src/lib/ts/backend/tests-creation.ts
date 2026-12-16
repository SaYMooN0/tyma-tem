import { ApiBackendService } from "../backend-service";
import type { Failure, EmptySuccess } from "../backend-result";
import type { DeliveredQuestion } from "./test-taking";
import type { Settings, TestContent, Answer, Cover, Navigation } from "./questions";
import type { FileReference, FileKind } from "$lib/components/content/types";
export interface DraftMain {
  name: string;
  cover: Cover;
  settings: Omit<Settings, "questionOrder">;
}
interface DraftReference {
  draftTestId: string;
}
export interface DraftCard extends DraftReference {
  name: string | null;
  cover: Cover | null;
  createdAt: string;
  updatedAt: string;
  bankQuestionCount: number;
  variantQuestionCount: number;
  navigation: Navigation;
  attemptDurationSeconds: number | null;
}
export interface Draft extends DraftReference {
  revision: number;
  content: TestContent;
  publication?: { publicationId: string; draftRevision: number; publishedVersion?: string | null } | null;
}
class TestsCreationService extends ApiBackendService {
  constructor() {
    super("tests-creation");
  }
  list(f: typeof fetch, token: string, signal: AbortSignal) {
    return this.GET<Failure, { items: DraftCard[] }>(f, "/drafts", { token, signal });
  }
  read(f: typeof fetch, token: string, id: string, signal?: AbortSignal) {
    return this.GET<Failure, Draft>(f, "/drafts/" + id, { token, signal });
  }
  create(f: typeof fetch, token: string, name: string) {
    return this.POST<Failure, DraftReference>(f, "/drafts", { name }, { token });
  }
  delete(f: typeof fetch, token: string, id: string, signal: AbortSignal) {
    return this.DELETE<Failure, EmptySuccess>(f, "/drafts/" + id, { token, signal });
  }
  save(f: typeof fetch, token: string, id: string, revision: number, content: TestContent) {
    return this.PUT<Failure, Draft>(f, `/drafts/${id}?revision=${revision}`, content, { token });
  }
  saveMain(f: typeof fetch, token: string, id: string, main: DraftMain, signal: AbortSignal) {
    return this.PUT<Failure, Draft>(f, "/drafts/" + id + "/main", main, { token, signal });
  }
  preview(f: typeof fetch, token: string, content: TestContent, seed: string, signal?: AbortSignal) {
    return this.POST<Failure, { items: DeliveredQuestion[] }>(
      f,
      "/drafts/preview",
      { content, seed },
      { token, signal }
    );
  }
  score(f: typeof fetch, token: string, content: TestContent, seed: string, answers: Record<string, Answer>) {
    return this.POST<Failure, { scores: (number | null)[] }>(
      f,
      "/drafts/preview",
      { content, seed, answers },
      { token }
    );
  }
  publish(f: typeof fetch, token: string, id: string, revision: number, signal?: AbortSignal) {
    return this.POST<Failure, { publicationId: string }>(f, `/drafts/${id}/publish?revision=${revision}`, undefined, {
      token,
      signal
    });
  }
  upload(f: typeof fetch, token: string, kind: FileKind, file: File, signal: AbortSignal) {
    const params = new URLSearchParams({ kind, fileName: file.name });
    return this.POST<Failure, FileReference>(
      f,
      "/attachments?" + params,
      kind === "file" ? file.slice(0, file.size, "application/octet-stream") : file,
      { token, signal }
    );
  }
  download(f: typeof fetch, token: string, key: string, signal: AbortSignal) {
    return this.file(f, "/attachments/" + encodeURIComponent(key), token, signal);
  }
}
export const ApiTestsCreationService = new TestsCreationService();
