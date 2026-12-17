import type { Choice, Question, TestContent } from "$lib/ts/backend/questions";

export const questionLimit = 100;
export const choiceLimit = 60;
export const questionKinds: Record<Question["kind"], string> = {
  SingleChoice: "Один ответ",
  MultipleChoice: "Несколько ответов",
  Matching: "Сопоставление",
  Classification: "Классификация",
  Ordering: "Упорядочивание",
  FreeInput: "Свободный ввод"
};

export function matches(question: Question, query: string, index?: number, source = "") {
  const needle = query.trim().toLocaleLowerCase("ru");
  return (
    !needle ||
    (index !== undefined && String(index + 1) === needle.replace(/^№\s*/, "")) ||
    [question.content, question.category, questionKinds[question.kind], source].some((text) =>
      text?.toLocaleLowerCase("ru").includes(needle)
    )
  );
}

export function blankChoice(): Choice {
  return { id: crypto.randomUUID(), text: "" };
}

export function newQuestion(source?: Question): Question {
  const questionId = crypto.randomUUID();
  return source
    ? { ...structuredClone(source), questionId }
    : {
        questionId,
        content: "",
        maxPoints: 1,
        kind: "SingleChoice",
        choices: [blankChoice(), blankChoice()],
        gradingRule: { mode: "Exact" },
        answerOrder: "Preserve"
      };
}

export function changeKind(question: Question, kind: Question["kind"]): Question {
  const grouped = kind === "Matching" || kind === "Classification";
  const values = question.kind === "Classification" ? question.categories : question.choices;
  const options = values?.length ? values : [blankChoice(), blankChoice()];
  const expected = question.expectedAnswer;
  const selected = typeof expected === "string" ? [expected] : Array.isArray(expected) ? expected : [];
  let pairs;
  if (grouped && expected && typeof expected === "object" && !Array.isArray(expected)) {
    const assigned = new Set<string>();
    const mapping: Record<string, string> = {};
    for (const item of question.items ?? []) {
      const id = expected[item.id];
      if (!id || (kind === "Matching" && assigned.has(id))) continue;
      assigned.add(id);
      mapping[item.id] = id;
    }
    pairs = mapping;
  }
  return {
    ...question,
    kind,
    answerOrder: kind === "Ordering" ? "Random" : question.answerOrder,
    expectedAnswer:
      kind === "Ordering"
        ? options.map((option) => option.id)
        : grouped
          ? pairs
          : question.kind === "SingleChoice" && kind === "MultipleChoice"
            ? selected
            : question.kind === "MultipleChoice" && kind === "SingleChoice" && selected.length === 1
              ? selected[0]
              : undefined,
    choices: kind === "FreeInput" || kind === "Classification" ? [] : options,
    items: grouped ? (question.items?.length ? question.items : [blankChoice(), blankChoice()]) : [],
    categories: kind === "Classification" ? options : [],
    gradingRule: { mode: kind === "FreeInput" ? "Manual" : kind === "MultipleChoice" ? "FullOrZero" : "Exact" }
  };
}

export function losesAnswers(question: Question, next: Question) {
  const typed = (items?: Choice[] | null) => items?.some((choice) => choice.text || choice.block);
  const key = question.expectedAnswer;
  if (key && Object.keys(key).length && question.kind !== "Ordering") {
    if (next.kind === "Ordering" || !next.expectedAnswer) return true;
    if (
      question.kind === "Classification" &&
      next.kind === "Matching" &&
      Object.keys(key).length !== Object.keys(next.expectedAnswer).length
    )
      return true;
  }
  return !!(
    (next.kind === "FreeInput" && (typed(question.choices) || typed(question.categories))) ||
    (!next.items?.length && typed(question.items)) ||
    question.gradingRule?.pattern
  );
}

export function withoutQuestion(slots: TestContent["structure"], id: string) {
  return slots.flatMap((slot) => {
    if (slot.filter || !slot.questionIds.includes(id)) return [slot];
    const questionIds = slot.questionIds.filter((candidate) => candidate !== id);
    return questionIds.length ? [{ ...slot, questionIds }] : [];
  });
}

export function timerValue(seconds: number) {
  if (seconds < 0) return { minutes: "", seconds: "" };
  return { minutes: String(Math.floor(seconds / 60)), seconds: String(seconds % 60) };
}

export function timerSeconds(value: ReturnType<typeof timerValue>) {
  if (!/^\d{0,4}$/.test(value.minutes) || !/^\d{0,2}$/.test(value.seconds) || Number(value.seconds) > 59) return;
  const seconds = Number(value.minutes) * 60 + Number(value.seconds);
  if (seconds > 0 && seconds <= 86400) return seconds;
}

const points = new Intl.NumberFormat("ru", { maximumFractionDigits: 10 });
const plural = new Intl.PluralRules("ru");
export function pointsLabel(score: number) {
  const form = plural.select(score);
  return points.format(score) + " " + (form === "one" ? "балл" : form === "few" ? "балла" : "баллов");
}

// A missing or deleted ID opens the overview. Never edit an unrelated question by default.
export function questionCursor(questions: Question[], id: string | null) {
  const index = questions.findIndex((question) => question.questionId === id);
  if (index < 0) return;
  return { index, previous: questions[index - 1]?.questionId, next: questions[index + 1]?.questionId };
}

export function draftTabUrl(href: string, tab: string, id?: string) {
  const url = new URL(href);
  url.searchParams.set("tab", tab);
  if (tab === "questions" && id) url.searchParams.set("question", id);
  else url.searchParams.delete("question");
  return url;
}
