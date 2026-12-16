import type { SessionActivity } from "./backend/test-taking";
import type { TestCard } from "./backend/tests-storage";

export type Counts = { planned: number; live: number; finished: number; attempts: number };
export const emptyCounts: Counts = { planned: 0, live: 0, finished: 0, attempts: 0 };
export function byTest(rows: Pick<SessionActivity, "testId" | "attempts" | "status">[]) {
  const map = new Map<string, Counts>();
  for (const row of rows) {
    const c = map.get(row.testId) ?? { ...emptyCounts };
    c.attempts += row.attempts;
    if (row.status === "Finished") c.finished++;
    else if (["Open", "Scheduled"].includes(row.status)) c.planned++;
    else if (["Preparing", "Ready", "Running", "Paused"].includes(row.status)) c.live++;
    map.set(row.testId, c);
  }
  return map;
}

const forms = new Intl.PluralRules("ru");
function plural(n: number, one: string, few: string, many: string) {
  const form = forms.select(n);
  return n + " " + (form === "one" ? one : form === "few" ? few : many);
}
export function attempts(n: number) {
  return n ? plural(n, "завершённая попытка", "завершённые попытки", "завершённых попыток") : "Тест ещё не проходили";
}
export function sessions(n: number, archive: boolean) {
  if (!n) return archive ? "Проведённых сессий нет" : "Предстоящих сессий нет";
  return archive
    ? plural(n, "проведённая сессия", "проведённые сессии", "проведённых сессий")
    : plural(n, "предстоящая сессия", "предстоящие сессии", "предстоящих сессий");
}
export function live(n: number) {
  return n === 1
    ? "Идёт сессия"
    : (forms.select(n) === "one" ? "Идёт " : "Идут ") + plural(n, "сессия", "сессии", "сессий");
}

export function testSort(archive: boolean) {
  return [
    { key: "date-desc", label: archive ? "Недавно в архиве" : "Сначала новые" },
    { key: "date-asc", label: archive ? "Давно в архиве" : "Сначала старые" },
    { key: "name-asc", label: "Название от А до Я" },
    { key: "name-desc", label: "Название от Я до А" },
    { key: "sessions-desc", label: "Больше сессий" },
    { key: "attempts-desc", label: "Больше попыток" }
  ];
}
const collator = new Intl.Collator("ru", { numeric: true, sensitivity: "accent" });
export function matchingTests<T extends Pick<TestCard, "testId" | "name" | "archived" | "archivedAt" | "publishedAt">>(
  items: T[],
  query: string,
  key: string,
  counts: Map<string, Counts>
) {
  const needle = query.trim().toLocaleLowerCase("ru");
  const date = (item: T) => Date.parse(item.archivedAt ?? item.publishedAt);
  const metric = (item: T) =>
    counts.get(item.testId)?.[key === "attempts-desc" ? "attempts" : item.archived ? "finished" : "planned"] ?? 0;
  return items
    .filter((item) => item.name.toLocaleLowerCase("ru").includes(needle))
    .sort((a, b) => {
      const delta = key.startsWith("name")
        ? collator.compare(a.name, b.name)
        : key.startsWith("date")
          ? date(a) - date(b)
          : metric(a) - metric(b);
      return (key.endsWith("asc") ? delta : -delta) || date(b) - date(a) || a.testId.localeCompare(b.testId);
    });
}
