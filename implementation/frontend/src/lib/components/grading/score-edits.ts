type Question = { questionId: string; score?: number | null; scoreSource?: string | null };
type Scores = Record<string, number | undefined>;
export type Edit = { id: string; before: number | null; value: number | null; conflict: boolean };

export function scoreEdits(questions: Question[], scores: Scores, conflicts: string[]): Edit[] {
  return questions.flatMap(({ questionId: id, score }) => {
    const before = score ?? null;
    const value = scores[id] ?? null;
    return value === before ? [] : [{ id, before, value, conflict: conflicts.includes(id) }];
  });
}

// The same three-way comparison applies to both a restored draft and a live refresh.
// Never resubmit a value the server already accepted after a lost response.
export function mergeScores(questions: Question[], edits: Edit[]) {
  const editable = new Set(questions.filter((q) => q.scoreSource !== "Automatic").map((q) => q.questionId));
  const scores: Scores = Object.fromEntries(questions.map((q) => [q.questionId, q.score ?? undefined]));
  const conflicts: string[] = [];
  if (Array.isArray(edits)) {
    for (const edit of edits) {
      if (!edit || !editable.has(edit.id) || !(edit.value === null || Number.isFinite(edit.value))) continue;
      const current = scores[edit.id] ?? null;
      if (current === edit.value) continue;
      if (edit.conflict || current !== edit.before) conflicts.push(edit.id);
      scores[edit.id] = edit.value ?? undefined;
    }
  }
  return { scores, conflicts };
}
