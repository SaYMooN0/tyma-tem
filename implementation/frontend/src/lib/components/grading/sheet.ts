import type { Results } from "$lib/ts/backend/results";
export type Participant = Results["participants"][number];
export type Attempt = Participant["attempts"][number];

export function pending(item: Pick<Participant, "attempts">) {
  return item.attempts.filter((a) => a.status === "Pending");
}
export function status(item: Pick<Participant, "attempts" | "status">) {
  return pending(item).length ? "Pending" : item.status;
}
export function nextWork(queue: string[], id: string) {
  const pos = queue.indexOf(id);
  return queue[pos + 1] ?? queue.find((other) => other !== id);
}
export function matchesPerson(query: string, name: string, group?: string | null) {
  const text = (name + " " + (group ?? "")).toLocaleLowerCase("ru").replaceAll("ё", "е");
  return query
    .toLocaleLowerCase("ru")
    .replaceAll("ё", "е")
    .trim()
    .split(/\s+/)
    .every((word) => text.includes(word));
}
