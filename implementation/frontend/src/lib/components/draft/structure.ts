import type { Question, TestContent } from "$lib/ts/backend/questions";

export type Slot = TestContent["structure"][number];
export type Group = { start: number; slots: Slot[]; slot: Slot };

export function fixedSlots(questions: Question[]): Slot[] {
  return questions.map(({ questionId }) => ({ kind: "Fixed", slotId: crypto.randomUUID(), questionIds: [questionId] }));
}

export function groupsOf(slots: Slot[]) {
  const groups: Group[] = [];
  let previous = "";
  for (const [start, slot] of slots.entries()) {
    const key =
      slot.kind === "Random" && (slot.groupId || slot.questionIds.length)
        ? JSON.stringify([slot.groupId, slot.filter, slot.questionDurationSeconds, slot.questionIds.toSorted()])
        : "";
    const last = groups.at(-1);
    if (last && key && previous === key) last.slots.push(slot);
    else groups.push({ start, slot, slots: [slot] });
    previous = key;
  }
  return groups;
}

export function positionLabel(group: Group) {
  return group.slots.length === 1
    ? String(group.start + 1)
    : group.start + 1 + "–" + (group.start + group.slots.length);
}

export function moveGroup(groups: Group[], from: number, to: number) {
  const next = groups.slice();
  const [moved] = next.splice(from, 1);
  next.splice(to, 0, moved);
  return next.flatMap((group) => group.slots);
}

export function assignedQuestions(slots: Slot[]) {
  // Mirror SlotAssignment on the server. Overlapping pools are allowed if every
  // position can still receive a different question.
  const owner = new Map<string, Slot>();
  function assign(slot: Slot, seen: Set<string>): boolean {
    for (const id of slot.questionIds) {
      if (seen.has(id)) continue;
      seen.add(id);
      const other = owner.get(id);
      if (!other || assign(other, seen)) {
        owner.set(id, slot);
        return true;
      }
    }
    return false;
  }
  return slots.toSorted((a, b) => a.questionIds.length - b.questionIds.length).every((slot) => assign(slot, new Set()));
}

export function compose(slots: Slot[], kind: Slot["kind"], ids: string[], count: number, edited?: Group) {
  const start = edited?.start ?? slots.length;
  const next = slots.slice();
  const groupId = kind === "Random" ? (edited?.slot.groupId ?? crypto.randomUUID()) : undefined;
  const created: Slot[] = Array.from({ length: kind === "Fixed" ? ids.length : count }, (_, index) => ({
    slotId: edited?.slots[index]?.slotId ?? crypto.randomUUID(),
    kind,
    questionIds: kind === "Fixed" ? [ids[index]] : ids.slice(),
    groupId,
    questionDurationSeconds: edited?.slot.questionDurationSeconds
  }));
  next.splice(start, edited?.slots.length ?? 0, ...created);
  return { next, created };
}

export function common(values: (number | undefined)[]) {
  return values.length && values.every((value) => value === values[0]) ? values[0] : undefined;
}

export function settings(
  group: Group,
  questions: Map<string, Question>,
  managed: boolean,
  reserved: ReadonlySet<string>
) {
  const members = group.slot.questionIds.map((id) => questions.get(id)).filter((q) => q !== undefined);
  const available = group.slot.kind === "Fixed" ? members : members.filter((q) => !reserved.has(q.questionId));
  const points = common(members.map((q) => q.maxPoints));
  const duration = managed ? common(available.map((q) => q.questionDurationSeconds ?? 0)) : 0;
  return {
    members,
    available,
    points,
    duration,
    score: points,
    time: group.slot.questionDurationSeconds ?? duration
  };
}

export function totalScore(rows: { slots: Slot[]; score: number | undefined }[]) {
  let total = 0;
  for (const { slots, score } of rows) {
    if (score === undefined) return;
    total += slots.length * score;
  }
  return total;
}

export function matchesFilter(question: Question, filter: NonNullable<Slot["filter"]>) {
  return question.maxPoints === filter.points && (!filter.category || question.category?.trim() === filter.category);
}

export function refreshFilters(content: TestContent) {
  for (const slot of content.structure) {
    const filter = slot.filter;
    if (!filter) continue;
    const ids = content.questions.filter((q) => matchesFilter(q, filter)).map((q) => q.questionId);
    if (ids.length !== slot.questionIds.length || ids.some((id, i) => id !== slot.questionIds[i]))
      slot.questionIds = ids;
  }
}
