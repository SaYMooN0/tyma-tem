export function duration(ms: number) {
  if (!ms) return "0 с";
  if (ms < 1000) return "< 1 с";
  const seconds = Math.floor(ms / 1000);
  const hours = Math.floor(seconds / 3600);
  const minutes = Math.floor(seconds / 60) % 60;
  return [hours ? hours + " ч" : "", minutes ? minutes + " мин" : "", (seconds % 60) + " с"].filter(Boolean).join(" ");
}

export const date = (value: string | number) =>
  new Date(value).toLocaleString("ru-RU", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit"
  });
export const clock = (value: string | number) => new Date(value).toLocaleTimeString("ru-RU");
