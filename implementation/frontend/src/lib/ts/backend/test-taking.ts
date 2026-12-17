import { ApiBackendService } from "../backend-service.ts";
import type { ContentItem } from "$lib/components/content/types";
import type { BackendResult, Failure, EmptySuccess } from "../backend-result";
import type { Body, Answer, Navigation, Presentation } from "./questions";
export type DeliveredQuestion = Body & {
  questionId: string;
  position: number;
  maxScore: number;
  questionDurationSeconds?: number | null;
  answerPresentation: Presentation;
  answer?: Answer | null;
  expectedAnswer?: Answer | null;
  explanation?: string | null;
};
export type Attempt = {
  attemptId: string;
  sessionId: string;
  attemptNumber: number;
  navigation: Navigation;
  currentPosition: number;
  questionCount: number;
  allowAnswerEditing: boolean;
  answeredCount: number;
  answeredPositions?: number[] | null;
  questions: DeliveredQuestion[];
  startedAt: string;
  serverTime: string;
  deadline?: string | null;
  questionDeadline?: string | null;
  finishedAt?: string | null;
  monitoringToken?: string | null;
  monitoringEnabled: boolean;
  obfuscationEnabled: boolean;
  blockSuspiciousActions?: boolean;
  preload?: string[];
};
export type Runtime = {
  sessionId: string;
  status: string;
  stateVersion: number;
  assignmentRevision: number;
  serverTime: string;
  attemptDurationSeconds?: number | null;
  navigation?: Navigation | null;
  participants?:
    | {
        studentId: string;
        connected: boolean;
        attemptId?: string | null;
        attemptsUsed: number;
        submittedAttempts: number;
        eligible: boolean;
      }[]
    | null;
  run?: {
    runId: string;
    currentPosition: number;
    questionCount: number;
    acceptingAnswers: boolean;
    paused: boolean;
    answerRevealed: boolean;
    question?: DeliveredQuestion | null;
    joinCode?: string | null;
    questionDeadline?: string | null;
    questionRemainingSeconds?: number | null;
  } | null;
  admitted: boolean;
  connectedStudentCount: number;
  completedStudentCount?: number | null;
  answeredStudentCount?: number | null;
  activeAttemptId?: string | null;
  remainingAttempts?: number | null;
  canStart?: boolean;
};

export type QuestionUnlock = Pick<DeliveredQuestion, "position" | "answer" | "expectedAnswer" | "explanation"> & {
  attemptId: string;
  key: string;
};
type WireAttempt = Attempt & { unlock?: QuestionUnlock };
type SaveReceipt = Pick<Attempt, "answeredCount" | "answeredPositions" | "serverTime" | "monitoringToken">;

function bytes(text: string) {
  const binary = atob(text);
  const buffer = new Uint8Array(binary.length);
  for (let i = 0; i < buffer.length; i++) buffer[i] = binary.charCodeAt(i);
  return buffer;
}

// Keep encrypted packets only for the lifetime of this attempt. A key never enters component state or storage.
export async function openAttempt(
  result: BackendResult<Failure, WireAttempt>,
  cached?: string[]
): Promise<BackendResult<Failure, Attempt>> {
  if (!result.isOk || !result.unlock) return decodeAttempt(result);
  try {
    const { unlock, ...attempt } = result;
    const { attemptId, position, answer, expectedAnswer, explanation } = unlock;
    const preload = result.preload ?? cached;
    if (
      attemptId !== attempt.attemptId ||
      position !== attempt.currentPosition ||
      preload?.length !== attempt.questionCount ||
      !preload?.[position] ||
      attempt.finishedAt
    )
      throw new Error();
    const packet = bytes(preload[position]);
    const key = await crypto.subtle.importKey("raw", bytes(unlock.key), "AES-GCM", false, ["decrypt"]);
    const data = await crypto.subtle.decrypt(
      {
        name: "AES-GCM",
        iv: packet.subarray(0, 12),
        additionalData: new TextEncoder().encode(attemptId + ":" + position)
      },
      key,
      packet.subarray(12)
    );
    const question: DeliveredQuestion = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(data));
    if (question.position !== position || !question.questionId) throw new Error();
    return decodeAttempt({ ...attempt, preload, questions: [{ ...question, answer, expectedAnswer, explanation }] });
  } catch {
    return { isOk: false, errKey: "FetchErr", fetchErrCase: "InvalidResponse" };
  }
}

function decodeAttempt(result: BackendResult<Failure, Attempt>): BackendResult<Failure, Attempt> {
  if (!result.isOk || !result.obfuscationEnabled || result.finishedAt) return result;

  const decoder = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true });
  function decode(text: string) {
    return decoder.decode(bytes(text));
  }

  function decodeBlock(block: ContentItem) {
    switch (block.type) {
      case "text":
        block.data.html = decode(block.data.html);
        break;
      case "formula":
        block.data.latex = decode(block.data.latex);
        break;
      case "mermaid":
        block.data.source = decode(block.data.source);
        break;
      case "code":
        block.data.code = decode(block.data.code);
        break;
    }
  }

  try {
    for (const question of result.questions) {
      if (question.content) question.content = decode(question.content);
      question.contentItems?.forEach(decodeBlock);
      const { choices, items, categories } = question.answerPresentation;
      for (const choice of [...choices, ...items, ...categories]) {
        if (choice.text) choice.text = decode(choice.text);
        if (choice.block) decodeBlock(choice.block);
      }
    }
    return result;
  } catch {
    return { isOk: false, errKey: "FetchErr", fetchErrCase: "InvalidResponse" };
  }
}

export type SessionActivity = {
  sessionId: string;
  testId: string;
  name: string;
  status: string;
  startsAt?: string | null;
  finishedAt?: string | null;
  attempts: number;
};
class TestTakingService extends ApiBackendService {
  constructor() {
    super("test-taking");
  }
  activity(f: typeof fetch, token: string, testId?: string, signal?: AbortSignal) {
    return this.GET<Failure, { items: SessionActivity[] }>(
      f,
      "/session-activity" + (testId ? "?testId=" + encodeURIComponent(testId) : ""),
      { token, signal }
    );
  }
  admit(f: typeof fetch, token: string, code: string, sessionId?: string) {
    return this.POST<Failure, { sessionId: string }>(f, "/admissions", { code, sessionId }, { token });
  }
  runtime(f: typeof fetch, token: string, id: string, signal?: AbortSignal) {
    return this.GET<Failure, Runtime>(f, `/sessions/${id}/runtime?preload=true`, { token, signal });
  }
  control(f: typeof fetch, token: string, id: string, command: string, payload?: unknown, idempotencyKey?: string) {
    const path = `/sessions/${id}/${command}`;
    return ["current-question", "answers-acceptance"].includes(command)
      ? this.PUT<Failure, Runtime>(f, path, payload, { token })
      : this.POST<Failure, Runtime>(f, path, payload, { token, idempotencyKey });
  }
  async attempt(
    f: typeof fetch,
    token: string,
    id: string,
    signal?: AbortSignal,
    cached?: string[]
  ): Promise<BackendResult<Failure, Attempt>> {
    const suffix = cached ? "?preload=true&cached=true" : "?preload=true";
    const response = await this.GET<Failure, WireAttempt>(f, "/attempts/" + id + suffix, { token, signal });
    const result = await openAttempt(response, cached);
    if (cached && response.isOk && !result.isOk && !signal?.aborted) return this.attempt(f, token, id, signal);
    return result;
  }
  start(f: typeof fetch, token: string, sessionId: string, idempotencyKey: string) {
    return this.POST<Failure, WireAttempt>(
      f,
      "/attempts/start?preload=true",
      { sessionId },
      { token, idempotencyKey }
    ).then(openAttempt);
  }
  save(f: typeof fetch, token: string, id: string, questionId: string, answer: Answer, renewMonitoring = false) {
    return this.PUT<Failure, SaveReceipt>(
      f,
      `/attempts/${id}/answers/${questionId}?preload=true` + (renewMonitoring ? "&renewMonitoring=true" : ""),
      { answer },
      { token }
    );
  }
  async position(f: typeof fetch, token: string, id: string, position: number, cached?: string[]) {
    const suffix = cached ? "?preload=true" : "";
    const response = await this.PUT<Failure, WireAttempt>(
      f,
      `/attempts/${id}/position` + suffix,
      { position },
      { token }
    );
    const result = await openAttempt(response, cached);
    if (response.isOk && !result.isOk) return this.attempt(f, token, id);
    return result;
  }
  submit(f: typeof fetch, token: string, id: string) {
    return this.POST<Failure, EmptySuccess>(f, `/attempts/${id}/submit`, undefined, { token });
  }
  download(f: typeof fetch, token: string, id: string, key: string, signal: AbortSignal) {
    return this.file(f, `/attempts/${id}/attachments/${encodeURIComponent(key)}`, token, signal);
  }
}
export const ApiTestTakingService = new TestTakingService();
