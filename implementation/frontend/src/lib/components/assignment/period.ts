import type { Assignment } from "$lib/ts/backend/sessions";

export type Boundary = { mode: "Manual" | "Scheduled"; date: string; time: string };
const pad = (n: number) => String(n).padStart(2, "0");

export function boundary(at?: string | null): Boundary {
  if (!at) return { mode: "Manual", date: "", time: "" };
  const d = new Date(at);
  return {
    mode: "Scheduled",
    date: [pad(d.getDate()), pad(d.getMonth() + 1), d.getFullYear()].join("."),
    time: pad(d.getHours()) + ":" + pad(d.getMinutes())
  };
}

export function asDate(value: Boundary) {
  if (value.mode === "Manual" || !/^\d{2}\.\d{2}\.\d{4}$/.test(value.date) || !/^\d{2}:\d{2}$/.test(value.time))
    return null;
  const [day, month, year] = value.date.split(".").map(Number);
  const [hour, minute] = value.time.split(":").map(Number);
  const d = new Date(year, month - 1, day, hour, minute);
  return d.getFullYear() === year &&
    d.getMonth() === month - 1 &&
    d.getDate() === day &&
    d.getHours() === hour &&
    d.getMinutes() === minute
    ? d
    : null;
}

export function schedule(value: Boundary, original?: string | null): Assignment["start"] {
  if (value.mode === "Manual") return { mode: "Manual" };
  const previous = boundary(original);
  const at =
    original && previous.date === value.date && previous.time === value.time ? original : asDate(value)?.toISOString();
  return { mode: "Scheduled", at };
}

export function duration(start: Date, end: Date) {
  const minutes = Math.floor((+end - +start) / 60000);
  if (minutes <= 0) return "";
  const d = Math.floor(minutes / 1440),
    h = Math.floor(minutes / 60) % 24,
    m = minutes % 60;
  return [d && d + " дн.", h && h + " ч", m && m + " мин"].filter(Boolean).join(" ");
}

const shortDate = new Intl.DateTimeFormat("ru-RU", { day: "numeric", month: "short" });
const weekday = new Intl.DateTimeFormat("ru-RU", { weekday: "long" });

export function groupCount(n: number) {
  const last = n % 10,
    teens = n % 100 >= 11 && n % 100 <= 14;
  return n + " " + (!teens && last === 1 ? "группа" : !teens && last >= 2 && last <= 4 ? "группы" : "групп");
}

export function sessionName(test: string, start: Boundary, end: Boundary, groups: number, people: number) {
  const from = asDate(start),
    to = asDate(end);
  let when = "";
  if (from && to && from.toDateString() !== to.toDateString()) {
    when = [from, to].map((d) => shortDate.format(d).replace(/\.$/, "")).join(" – ");
  } else if (from || to) {
    const day = weekday.format(from ?? to ?? undefined);
    when = day[0].toLocaleUpperCase("ru") + day.slice(1);
  }
  const who = [groups && groupCount(groups), people && people + " чел."].filter(Boolean).join(" и ");
  const name = [when, who, test.trim()].filter(Boolean).join(", ");
  if (name.length <= 200) return name;
  return (
    name
      .slice(0, 199)
      .replace(/[\uD800-\uDBFF]$/, "")
      .trimEnd() + "…"
  );
}

export function checkPeriod(start: Boundary, end: Boundary, now: Date) {
  const from = asDate(start),
    to = asDate(end);
  function invalid(point: Boundary, field: "start" | "end") {
    const part = asDate({ ...point, time: "12:00" }) ? "время" : "дата";
    return {
      field,
      part,
      message: "Проверьте " + (part === "дата" ? "дату" : "время") + (field === "start" ? " начала." : " завершения.")
    };
  }
  if (start.mode === "Scheduled" && !from) return invalid(start, "start");
  if (end.mode === "Scheduled" && !to) return invalid(end, "end");
  if (to && from && to <= from) return { field: "end", part: "время", message: "Завершение должно быть позже начала." };
  if (to && to <= now) return { field: "end", part: "дата", message: "Выберите время завершения в будущем." };
  return null;
}

export function localMoment(at: string) {
  const { date, time } = boundary(at);
  return date + ", " + time;
}

export function versionTime(at: string) {
  return localMoment(at) + ":" + pad(new Date(at).getSeconds());
}
