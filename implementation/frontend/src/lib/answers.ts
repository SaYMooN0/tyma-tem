import type { Answer, Presentation } from "./ts/backend/questions";

export function sameAnswer(value: Answer, saved: Answer | null | undefined): boolean {
  if (value === saved) return true;
  if (saved == null || typeof value === "string" || typeof saved === "string") return false;
  if (Array.isArray(value))
    return Array.isArray(saved) && value.length === saved.length && value.every((id, index) => id === saved[index]);
  if (Array.isArray(saved)) return false;
  const keys = Object.keys(value);
  return keys.length === Object.keys(saved).length && keys.every((key) => value[key] === saved[key]);
}

export function answerText(presentation: Presentation, answer: Answer | null | undefined): string {
  if (answer === null || answer === undefined) return "—";
  const options = presentation.kind === "Classification" ? presentation.categories : presentation.choices;
  const text = (id: string) => options.find((option) => option.id === id)?.text ?? id;
  if (typeof answer === "string") return presentation.kind === "FreeInput" ? answer : text(answer);
  if (Array.isArray(answer)) return answer.map(text).join(", ");
  return Object.entries(answer)
    .map(([id, value]) => `${presentation.items.find((item) => item.id === id)?.text ?? id} → ${text(value)}`)
    .join(", ");
}
