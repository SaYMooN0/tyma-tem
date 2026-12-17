import type { EventKind } from "./events";
import type { Entry } from "./timeline";

export type CatalogQuestion = { id: string; title: string };
export const groups = [
  { label: "Окно и вкладка", color: "var(--primary)" },
  { label: "Буфер обмена", color: "#23818e" },
  { label: "Выделение и меню", color: "#cb8125" },
  { label: "Скриншот и DevTools", color: "#9061af" }
] as const;
export const category = {
  page_hidden: 0,
  window_blurred: 0,
  page_reloaded: 0,
  text_copied: 1,
  text_cut: 1,
  text_pasted: 1,
  text_selected: 2,
  context_menu_opened: 2,
  devtools_suspected: 3,
  screenshot_suspected: 3,
  window_focused: null,
  page_visible: null
} satisfies Record<EventKind, number | null>;

export function signalGroup(entry: Entry) {
  return entry.signal ? category[entry.signal.type] : null;
}

function bucket(question: CatalogQuestion, number?: number) {
  return {
    ...question,
    number,
    total: 0,
    counts: groups.map(() => 0),
    types: new Map<EventKind, number>(),
    people: new Map<string, number>()
  };
}
function increment<K>(map: Map<K, number>, key: K) {
  map.set(key, (map.get(key) ?? 0) + 1);
}

export function distribution(entries: Entry[], catalog: CatalogQuestion[]) {
  const byId = new Map(catalog.map((q, index) => [q.id, bucket(q, index + 1)]));
  const people = new Set<string>();
  let total = 0;
  for (const entry of entries) {
    const signal = entry.signal;
    if (!signal) continue;
    const index = category[signal.type];
    if (index === null) continue;
    const id = signal.questionId;
    let item = byId.get(id);
    if (!item) {
      item = bucket({ id, title: "" });
      byId.set(id, item);
    }
    item.total++;
    item.counts[index]++;
    increment(item.types, signal.type);
    increment(item.people, entry.studentId);
    people.add(entry.studentId);
    total++;
  }
  const questions = [...byId.values()];
  const ranked = [...questions].sort((a, b) => b.total - a.total || b.people.size - a.people.size);
  return { questions, ranked, byId, people: people.size, total };
}

export type Distribution = ReturnType<typeof distribution>;
export type LogMode = "all" | "signals" | "flow" | "question";

export function matchesLog(entry: Entry, mode: LogMode, questionId: string, studentId: string) {
  if (studentId && entry.studentId !== studentId) return false;
  switch (mode) {
    case "all":
      return true;
    case "flow":
      return !entry.signal;
    case "signals":
      return signalGroup(entry) != null;
    case "question":
      return entry.signal?.questionId === questionId && signalGroup(entry) != null;
  }
}
