import { confirmed, type ConfirmedEvent, type EventRow, type EventKind } from "./events.ts";

import { signalGroup } from "./signals.ts";

export type Step = {
  studentId: string;
  attemptId: string;
  attemptNumber: number;
  at: string;
  position?: number | null;
  questionId?: string | null;
  kind: "Started" | "Submitted" | "Navigated" | "Answered" | "Edited";
};
export type Entry = {
  id: string;
  studentId: string;
  attemptId: string;
  attemptNumber?: number;
  at: string;
  time: number;
  position?: number | null;
  questionId?: string | null;
  kind: Step["kind"] | EventKind;
  signal?: ConfirmedEvent;
};

// Метки сервера и браузера могут использовать разные часовые пояса и точность.
export function timeline(steps: Step[], rows: EventRow[], questions: string[] = []) {
  const entries: Entry[] = [];
  const attempts = new Map<string, number>();
  const questionPositions = new Map(questions.map((id, i) => [id, i]));
  const positions = new Map<string, number>();
  for (const [index, step] of steps.entries()) {
    attempts.set(step.attemptId, step.attemptNumber);
    if (step.position != null && step.questionId) positions.set(step.attemptId + ":" + step.questionId, step.position);
    entries.push({ ...step, time: Date.parse(step.at), id: "step-" + index });
  }
  for (const row of rows) {
    const signal = confirmed(row);
    const index = questionPositions.get(row.questionId);
    entries.push({
      signal,
      questionId: row.questionId,
      kind: signal.type,
      id: row.eventId,
      time: Date.parse(row.occurredAt),
      at: row.occurredAt,
      studentId: row.studentId,
      attemptId: row.attemptId,
      attemptNumber: attempts.get(row.attemptId),
      position: index ?? positions.get(row.attemptId + ":" + row.questionId)
    });
  }
  const rank = (e: Entry) => (e.kind === "Started" ? -1 : e.kind === "Submitted" ? 1 : 0);
  return entries.sort((a, b) => a.time - b.time || rank(a) - rank(b));
}

export function overview(entries: Entry[], roster: string[]) {
  const people = new Map<string, { attempts: Map<string, number | undefined>; signals: number; submitted: number }>();
  function person(id: string) {
    const item = people.get(id);
    if (item) return item;
    const created = { attempts: new Map<string, number | undefined>(), signals: 0, submitted: 0 };
    people.set(id, created);
    return created;
  }
  for (const id of roster) person(id);
  for (const entry of entries) {
    const item = person(entry.studentId);
    item.attempts.set(entry.attemptId, entry.attemptNumber);
    if (signalGroup(entry) != null) item.signals++;
    if (entry.kind === "Submitted") item.submitted++;
  }
  return people;
}
