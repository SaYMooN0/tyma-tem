import type { Answer, Presentation } from "$lib/ts/backend/questions";

export type Associations = Record<string, string>;

export function moveItem(order: string[], from: number, to: number) {
  if (from === to || from < 0 || from >= order.length || to < 0 || to >= order.length) return order;
  const next = [...order];
  next.splice(to, 0, ...next.splice(from, 1));
  return next;
}

export function assign(pairs: Associations, item: string, target?: string, unique = false) {
  const next = { ...pairs };
  if (unique && target) {
    for (const id of Object.keys(next)) if (next[id] === target) delete next[id];
  }
  if (target) next[item] = target;
  else delete next[item];
  return next;
}

export function emptyAnswer(view: Presentation): Answer {
  switch (view.kind) {
    case "Ordering":
      return view.choices.map((option) => option.id);
    case "MultipleChoice":
      return [];
    case "Matching":
    case "Classification":
      return {};
    default:
      return "";
  }
}

// A draft may be partial, but it must still refer to options in the delivered question.
export function validAnswer(view: Presentation, value: unknown, partial = false): value is Answer {
  if (view.kind === "FreeInput")
    return typeof value === "string" && value.length <= 4000 && !value.includes("\0") && (partial || !!value.trim());
  const ids = new Set((view.kind === "Classification" ? view.categories : view.choices).map((o) => o.id));
  if (view.kind === "SingleChoice") return typeof value === "string" && ids.has(value);
  if (view.kind === "Ordering" || view.kind === "MultipleChoice") {
    return (
      Array.isArray(value) &&
      new Set(value).size === value.length &&
      value.every((id) => ids.has(id)) &&
      (view.kind === "Ordering" ? value.length === ids.size : partial || value.length > 0)
    );
  }
  if (!value || typeof value !== "object" || Array.isArray(value)) return false;
  const itemIds = new Set(view.items.map((item) => item.id));
  const pairs = Object.entries(value);
  return (
    (partial || pairs.length === itemIds.size) &&
    pairs.every(([item, choice]) => itemIds.has(item) && ids.has(choice)) &&
    (view.kind === "Classification" || new Set(Object.values(value)).size === pairs.length)
  );
}
