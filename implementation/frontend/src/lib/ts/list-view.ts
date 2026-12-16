import type { DraftCard } from "$lib/ts/backend/tests-creation";

export const sortOptions = [
  { key: "updated-desc", label: "Недавно изменённые" },
  { key: "updated-asc", label: "Давно изменённые" },
  { key: "created-desc", label: "Недавно созданные" },
  { key: "created-asc", label: "Давно созданные" },
  { key: "name-asc", label: "Название от А до Я" },
  { key: "name-desc", label: "Название от Я до А" }
] as const;
export type SortOption = (typeof sortOptions)[number];

export function currentSort(params: Pick<URLSearchParams, "get">) {
  return sortOptions.find(({ key }) => key === params.get("sort")) ?? sortOptions[0];
}

export function viewUrl(url: string, query: string, sort: { key: string }, defaultKey: string = sortOptions[0].key) {
  const next = new URL(url);
  if (query) next.searchParams.set("q", query);
  else next.searchParams.delete("q");
  if (sort.key === defaultKey) next.searchParams.delete("sort");
  else next.searchParams.set("sort", sort.key);
  return next;
}

const collator = new Intl.Collator("ru", { numeric: true, sensitivity: "accent" });
export function matchingDrafts(items: DraftCard[], query: string, sort: SortOption) {
  const needle = query.trim().toLocaleLowerCase("ru");
  const matches = items.filter((item) => !needle || item.name?.toLocaleLowerCase("ru").includes(needle));
  const sign = sort.key.endsWith("-asc") ? 1 : -1;
  return matches.sort((a, b) => {
    const delta = sort.key.startsWith("name")
      ? collator.compare(a.name ?? "", b.name ?? "")
      : sort.key.startsWith("created")
        ? Date.parse(a.createdAt) - Date.parse(b.createdAt)
        : Date.parse(a.updatedAt) - Date.parse(b.updatedAt);
    return sign * delta || b.updatedAt.localeCompare(a.updatedAt) || a.draftTestId.localeCompare(b.draftTestId);
  });
}

const minutes = new Intl.RelativeTimeFormat("ru", { numeric: "always" });
const time = new Intl.DateTimeFormat("ru", { hour: "2-digit", minute: "2-digit" });
const date = new Intl.DateTimeFormat("ru", { day: "numeric", month: "long", year: "numeric" });
export function fullDate(value: Date) {
  return date.format(value) + " в " + time.format(value);
}
export function modifiedLabel(value: Date, now: Date) {
  const elapsed = Math.floor((now.getTime() - value.getTime()) / 60000);
  if (elapsed < 1) return "Только что";
  if (elapsed < 60) return minutes.format(-elapsed, "minute");
  if (value.toDateString() === now.toDateString()) return "Сегодня в " + time.format(value);
  const yesterday = new Date(now);
  yesterday.setDate(yesterday.getDate() - 1);
  if (value.toDateString() === yesterday.toDateString()) return "Вчера в " + time.format(value);
  return fullDate(value);
}
const questionForms = new Intl.PluralRules("ru");
export function questionCount(count: number) {
  const form = questionForms.select(count);
  return count + " " + (form === "one" ? "вопрос" : form === "few" ? "вопроса" : "вопросов");
}

export function timeLimit(seconds?: number | null) {
  if (!seconds || seconds < 0) return "Без лимита";
  const hours = Math.floor(seconds / 3600),
    mins = Math.floor(seconds / 60) % 60,
    secs = seconds % 60;
  if (hours && secs) return [hours, mins, secs].map((n) => String(n).padStart(2, "0")).join(":");
  return [hours && hours + " ч", mins && mins + " мин", secs && secs + " с"].filter(Boolean).join(" ");
}
