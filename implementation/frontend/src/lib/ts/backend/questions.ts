import type { ContentItem, FileReference } from "$lib/components/content/types";
export type Answer = string | string[] | Record<string, string>;
export type Choice = { id: string; text: string; block?: ContentItem | null };
export const maxAttachmentBytes = 16 * 1024 * 1024;
export const presets = ["hills", "orbit", "waves", "steps", "arches", "prism", "diamonds"] as const;
export type Preset = (typeof presets)[number];
export type Cover = { preset: Preset; file?: null } | { preset?: null; file: FileReference };
export const coverImageTypes: readonly string[] = ["image/png", "image/jpeg", "image/webp", "image/gif", "image/avif"];
export function coverFileError(file: Pick<File, "name" | "type" | "size">) {
  if (file.size === 0) return "Файл пуст. Выберите другое изображение.";
  if (file.size > maxAttachmentBytes) return "Размер изображения не должен превышать 16 МиБ.";
  if (!coverImageTypes.includes(file.type)) return "Выберите PNG, JPEG, WebP, GIF или AVIF.";
  if (!file.name.trim() || file.name.length > 255 || /[\p{Cc}/\\]/u.test(file.name))
    return "Переименуйте файл. Используйте до 255 символов без слешей.";
  return "";
}

export const kinds = ["SingleChoice", "MultipleChoice", "Matching", "Classification", "Ordering", "FreeInput"] as const;
type Kind = (typeof kinds)[number];
export type Order = "Preserve" | "Random";
export type Navigation = "FreeNavigation" | "OnlyForward" | "SharedAndControlled";
export type Rule = { mode: "Exact" | "FullOrZero" | "Proportional" | "Manual" | "Regex"; pattern?: string | null };
export type Body = { content?: string | null; contentItems?: ContentItem[] | null };
export type Question = Body & {
  questionId: string;
  bankSource?: { testId: string; questionId: string } | null;
  maxPoints: number;
  category?: string | null;
  explanation?: string | null;
  kind: Kind;
  choices?: Choice[] | null;
  items?: Choice[] | null;
  categories?: Choice[] | null;
  expectedAnswer?: Answer | null;
  answerOrder?: Order | null;
  gradingRule?: Rule | null;
  questionDurationSeconds?: number | null;
};
export type Settings = {
  navigation: Navigation;
  questionOrder: Order;
  allowAnswerEditing: boolean;
  attemptDurationSeconds?: number | null;
  resultVisibility: { mode: "Visible" | "Hidden" | "VisibleAfterDate"; at?: string | null };
  correctAnswersVisibility: { mode: "Never" | "AfterAttempt" | "AfterSession" | "AfterDate"; at?: string | null };
};
export type TestContent = {
  cover?: Cover | null;
  name?: string | null;
  questions: Question[];
  structure: {
    slotId: string;
    kind: "Fixed" | "Random";
    questionIds: string[];
    groupId?: string | null;
    filter?: { points: number; category?: string | null } | null;
    questionDurationSeconds?: number | null;
  }[];
  settings: Settings;
};
export type Presentation = { kind: Kind; choices: Choice[]; items: Choice[]; categories: Choice[] };
export function defaultContent(raw: Partial<TestContent>): TestContent {
  const settings = raw.settings;
  return {
    ...raw,
    questions: raw.questions ?? [],
    structure: (raw.structure ?? []).map((slot) => ({ ...slot, questionIds: slot.questionIds ?? [] })),
    settings: {
      navigation: "FreeNavigation",
      questionOrder: "Preserve",
      allowAnswerEditing: true,
      attemptDurationSeconds: 1200,
      ...settings,
      resultVisibility: settings?.resultVisibility ?? { mode: "Visible" },
      correctAnswersVisibility: settings?.correctAnswersVisibility ?? { mode: "Never" }
    }
  };
}
