export type Region = "test" | "other";
type Selection = { region: Region; characterCount: number };
type Payloads = {
  page_hidden: { visibilityState: "hidden" };
  page_visible: { visibilityState: "visible"; durationMs: number };
  window_blurred: { focused: false };
  window_focused: { focused: true; durationMs: number };
  text_selected: Selection;
  text_copied: Selection;
  text_cut: Selection;
  text_pasted: Selection & { text: string };
  context_menu_opened: { region: Region };
  page_reloaded: { navigationType: "reload" };
  screenshot_suspected: {
    method: "shortcut";
    shortcut:
      | "PrintScreen"
      | "Win+PrintScreen"
      | "Alt+PrintScreen"
      | "Win+Shift+S"
      | "Cmd+Shift+3"
      | "Cmd+Shift+4"
      | "Cmd+Shift+5";
  };
  devtools_suspected:
    | { method: "shortcut"; reason: "F12" | `Ctrl+Shift+${"I" | "J" | "C"}` | `Cmd+Option+${"I" | "J" | "C"}` }
    | { method: "geometry"; reason: "width_gap" | "height_gap" };
};
export type EventKind = keyof Payloads;
export type EventData = { [K in EventKind]: { type: K; payload: Payloads[K] } }[EventKind];
type Signal = { [K in EventKind]: { type: K } & Payloads[K] }[EventKind];
export type EventInput = {
  eventId: string;
  questionId: string;
  sequence: number;
  pageInstanceId: string;
  occurredAt: string;
  signal: Signal;
};
export type EventRow = EventInput & { studentId: string; attemptId: string; receivedAt: string };
export type MonitoringEvent = EventData;
export type ConfirmedEvent = EventData & Omit<EventRow, "signal">;
export function confirmed(row: EventRow): ConfirmedEvent {
  const { signal, ...metadata } = row;
  return { ...metadata, type: signal.type, payload: signal } as ConfirmedEvent;
}
export function eventInput(
  data: EventData,
  questionId: string,
  pageInstanceId: string,
  sequence: number,
  now = Date.now(),
  startedAt?: string
): EventInput {
  // Date.parse drops submillisecond precision. An immediate signal must not predate the attempt.
  const millis = Math.ceil(now);
  return {
    questionId,
    pageInstanceId,
    sequence,
    eventId: crypto.randomUUID(),
    occurredAt: startedAt && millis === Date.parse(startedAt) ? startedAt : new Date(millis).toISOString(),
    signal: { type: data.type, ...data.payload } as Signal
  };
}
export function counters(rows: EventRow[]) {
  const counts: Partial<Record<EventKind, number>> = {};
  for (const row of rows) {
    const type = row.signal.type;
    if (type !== "window_focused" && type !== "page_visible") counts[type] = (counts[type] ?? 0) + 1;
  }
  return counts;
}
