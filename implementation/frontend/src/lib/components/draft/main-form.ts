import type { Cover, Navigation, Settings, TestContent } from "$lib/ts/backend/questions";
import type { DraftMain } from "$lib/ts/backend/tests-creation";

type Visibility = Settings["resultVisibility"] | Settings["correctAnswersVisibility"];
type Duration = { enabled: boolean; hours: string; minutes: string; remainder: number };
export type CoverChoice = Cover | File;
export type MainForm = {
  name: string;
  cover: CoverChoice;
  navigation: Navigation;
  duration: Duration;
  allowAnswerEditing: boolean;
  blockSuspiciousActions: boolean;
  resultVisibility: Settings["resultVisibility"];
  correctAnswersVisibility: Settings["correctAnswersVisibility"];
};

export const labels = {
  name: "Название теста",
  cover: "Обложка",
  navigation: "Режим прохождения",
  duration: "Время на попытку",
  allowAnswerEditing: "Изменение ответов",
  blockSuspiciousActions: "Запретить подозрительные действия",
  resultVisibility: "Показ оценок",
  correctAnswersVisibility: "Показ правильных ответов"
} satisfies Record<keyof MainForm, string>;
export const resultOptions = [
  { value: "Visible", label: "Сразу" },
  { value: "Hidden", label: "Скрыты" },
  { value: "VisibleAfterDate", label: "После даты" }
] as const;
export const answerOptions = [
  { value: "Never", label: "Никогда" },
  { value: "AfterAttempt", label: "После попытки" },
  { value: "AfterSession", label: "После сессии" },
  { value: "AfterDate", label: "После даты" }
] as const;

export function usesDate(setting: Visibility) {
  return setting.mode === "VisibleAfterDate" || setting.mode === "AfterDate";
}

function active<V extends Visibility>(setting: V) {
  return { ...setting, at: usesDate(setting) ? (setting.at ?? null) : null };
}

export function localDate(at?: string | null) {
  if (!at) return "";
  const d = new Date(at);
  if (!Number.isFinite(d.getTime())) return "";
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
}

export function fromContent(content: TestContent, previous?: MainForm): MainForm {
  const {
    navigation,
    allowAnswerEditing,
    attemptDurationSeconds: seconds,
    resultVisibility,
    correctAnswersVisibility
  } = content.settings;
  const duration = seconds ?? 1200;
  const managed = navigation === "SharedAndControlled";
  return {
    name: content.name ?? "",
    cover: content.cover ?? { preset: "hills" },
    navigation,
    allowAnswerEditing,
    blockSuspiciousActions: content.settings.blockSuspiciousActions ?? false,
    duration:
      seconds == null && previous
        ? { ...previous.duration, enabled: managed && previous.duration.enabled }
        : {
            enabled: seconds != null && !managed,
            hours: String(Math.floor(duration / 3600)),
            minutes: String(Math.floor(duration / 60) % 60),
            remainder: duration % 60
          },
    resultVisibility: { ...resultVisibility, at: resultVisibility.at ?? previous?.resultVisibility.at },
    correctAnswersVisibility: {
      ...correctAnswersVisibility,
      at: correctAnswersVisibility.at ?? previous?.correctAnswersVisibility.at
    }
  };
}

export function attemptSeconds(form: MainForm) {
  const { enabled, hours, minutes, remainder } = form.duration;
  if (form.navigation === "SharedAndControlled" || !enabled) return null;
  return Number(hours) * 3600 + Number(minutes) * 60 + remainder;
}

export function durationError(form: MainForm): { part: "hours" | "minutes"; message: string } | undefined {
  const seconds = attemptSeconds(form);
  if (seconds === null) return;
  const { hours, minutes } = form.duration;
  if (!/^\d{0,2}$/.test(hours) || Number(hours) > 24) return { part: "hours", message: "Укажите от 0 до 24 часов." };
  if (!/^\d{0,2}$/.test(minutes) || Number(minutes) > 59)
    return { part: "minutes", message: "Укажите от 0 до 59 минут." };
  if (seconds > 86400) return { part: "minutes", message: "Максимальное время на попытку — 24 часа." };
  if (!Number.isInteger(seconds) || seconds < 1)
    return { part: "minutes", message: "Укажите время больше нуля или отключите ограничение." };
}

export function formErrors(form: MainForm) {
  const errors: Partial<Record<keyof MainForm, string>> = {};
  if (!form.name.trim() || form.name.trim().length > 200) errors.name = "Введите название от 1 до 200 символов.";
  const issue = durationError(form);
  if (issue) errors.duration = issue.message;
  for (const key of ["resultVisibility", "correctAnswersVisibility"] as const) {
    if (usesDate(form[key]) && !localDate(form[key].at)) errors[key] = "Укажите дату и время показа.";
  }
  return errors;
}

export function mainPayload(form: MainForm, cover: Cover): DraftMain {
  return {
    name: form.name.trim(),
    cover,
    settings: {
      navigation: form.navigation,
      allowAnswerEditing: form.allowAnswerEditing,
      blockSuspiciousActions: form.blockSuspiciousActions,
      attemptDurationSeconds: attemptSeconds(form),
      resultVisibility: active(form.resultVisibility),
      correctAnswersVisibility: active(form.correctAnswersVisibility)
    }
  };
}

export function isFile(choice: CoverChoice): choice is File {
  return typeof File !== "undefined" && choice instanceof File;
}
export function sameCover(a: CoverChoice, b: CoverChoice) {
  if (isFile(a) || isFile(b)) return a === b;
  return a.preset ? a.preset === b.preset : a.file?.objectKey === b.file?.objectKey;
}

export function changedFields(saved: MainForm, form: MainForm) {
  return (Object.keys(labels) as (keyof MainForm)[]).filter((key) => {
    switch (key) {
      case "cover":
        return !sameCover(saved.cover, form.cover);
      case "name":
        return saved.name.trim() !== form.name.trim();
      case "duration":
        // The teacher controls time per question. Switching modes alone is a single change.
        return (
          form.navigation !== "SharedAndControlled" &&
          (attemptSeconds(saved) !== attemptSeconds(form) || !!durationError(form))
        );
      case "resultVisibility":
      case "correctAnswersVisibility":
        return (
          form[key].mode !== saved[key].mode || localDate(active(form[key]).at) !== localDate(active(saved[key]).at)
        );
      default:
        return form[key] !== saved[key];
    }
  });
}

export function changeCount(count: number) {
  const last = count % 10,
    teens = count % 100 >= 11 && count % 100 <= 14;
  if (!teens && last === 1) return count + " несохранённое изменение";
  return count + (!teens && last >= 2 && last <= 4 ? " несохранённых изменения" : " несохранённых изменений");
}

export function displayDuration(form: MainForm) {
  const total = attemptSeconds(form);
  if (total === null) return "Без ограничения";
  if (formErrors(form).duration) return "Некорректное время";
  return [
    Math.floor(total / 3600) && Math.floor(total / 3600) + " ч",
    Math.floor(total / 60) % 60 && (Math.floor(total / 60) % 60) + " мин",
    total % 60 && (total % 60) + " с"
  ]
    .filter(Boolean)
    .join(" ");
}

export function displayVisibility(setting: Visibility) {
  if (usesDate(setting))
    return setting.at && localDate(setting.at)
      ? "С " +
          new Intl.DateTimeFormat("ru-RU", { dateStyle: "medium", timeStyle: "short" }).format(new Date(setting.at))
      : "Дата не указана";
  return [...resultOptions, ...answerOptions].find((option) => option.value === setting.mode)?.label;
}

// Files are immutable. Keep the original reference so a retry can reuse a successful upload.
export function copyMain(form: MainForm): MainForm {
  return {
    ...form,
    duration: { ...form.duration },
    resultVisibility: { ...form.resultVisibility },
    correctAnswersVisibility: { ...form.correctAnswersVisibility }
  };
}

function unchanged(key: keyof MainForm, submitted: MainForm, current: MainForm) {
  if (key === "cover") return sameCover(submitted.cover, current.cover);
  return JSON.stringify(submitted[key]) === JSON.stringify(current[key]);
}

export function afterSave(content: TestContent, submitted: MainForm, current: MainForm) {
  const value = fromContent(content, submitted);
  for (const key of Object.keys(labels) as (keyof MainForm)[]) {
    if (!unchanged(key, submitted, current)) Object.assign(value, { [key]: current[key] });
  }
  return value;
}

export function fieldMessages(fields: Record<string, string[]>, submitted: MainForm, current: MainForm) {
  const errors: Partial<Record<keyof MainForm, string>> = {};
  for (const [path, messages] of Object.entries(fields)) {
    const field = path.replace(/^settings\./, "").split(".")[0];
    const key = field === "attemptDurationSeconds" ? "duration" : field;
    if (key === "duration" && submitted.navigation !== current.navigation) continue;
    if (Object.hasOwn(labels, key) && unchanged(key as keyof MainForm, submitted, current))
      errors[key as keyof MainForm] ??= messages[0];
  }
  return errors;
}
