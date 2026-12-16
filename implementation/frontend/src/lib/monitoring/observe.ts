import type { EventData, Region } from "./events";

function region(node: EventTarget | null): Region {
  const element = node instanceof Element ? node : node instanceof Node ? node.parentElement : null;
  return element?.closest("[data-test]") ? "test" : "other";
}

function selected(target: EventTarget | null = document.activeElement) {
  if (target instanceof HTMLTextAreaElement || (target instanceof HTMLInputElement && target.selectionStart !== null)) {
    const start = target.selectionStart ?? 0;
    const end = target.selectionEnd ?? 0;
    return { node: target, start, end, size: end - start, region: region(target), tail: target };
  }
  const selection = window.getSelection();
  return {
    node: selection?.anchorNode ?? target,
    tail: selection?.focusNode ?? target,
    start: selection?.anchorOffset ?? 0,
    end: selection?.focusOffset ?? 0,
    size: selection?.toString().length ?? 0,
    region: region(selection?.anchorNode ?? target)
  };
}

type Screenshot = Extract<EventData, { type: "screenshot_suspected" }>["payload"]["shortcut"];
type DeveloperTools = Extract<EventData, { type: "devtools_suspected" }>["payload"];
function screenshot(event: KeyboardEvent): Screenshot | undefined {
  if (event.key === "PrintScreen") {
    if (event.metaKey) return "Win+PrintScreen";
    if (event.altKey) return "Alt+PrintScreen";
    return "PrintScreen";
  }
  if (!event.metaKey || !event.shiftKey || event.altKey || event.ctrlKey) return;
  if (event.code === "KeyS") return "Win+Shift+S";
  if (event.code === "Digit3") return "Cmd+Shift+3";
  if (event.code === "Digit4") return "Cmd+Shift+4";
  if (event.code === "Digit5") return "Cmd+Shift+5";
}

function developerTools(event: KeyboardEvent): DeveloperTools | undefined {
  if (event.key === "F12" && !event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey)
    return { method: "shortcut", reason: "F12" };
  const letter = event.code.slice(3);
  if (!event.code.startsWith("Key") || (letter !== "I" && letter !== "J" && letter !== "C")) return;
  if (event.ctrlKey && event.shiftKey && !event.altKey && !event.metaKey)
    return { method: "shortcut", reason: `Ctrl+Shift+${letter}` };
  if (event.altKey && event.metaKey && !event.ctrlKey && !event.shiftKey)
    return { method: "shortcut", reason: `Cmd+Option+${letter}` };
}

const gap = () => [Math.max(0, outerWidth - innerWidth), Math.max(0, outerHeight - innerHeight)] as const;

export function observeActions(signal: AbortSignal, emit: (data: EventData) => void) {
  let hiddenAt: number | undefined;
  let blurredAt: number | undefined;
  let selectionUntil = 0;
  let pointer = false;
  let timer: number | undefined;
  let last: ReturnType<typeof selected> | undefined;
  let latest: ReturnType<typeof selected> | undefined;
  let geometryOpen = false;
  let baseline = gap();
  let devTime = -Infinity;
  let screenTime = -Infinity;
  const screenKeys = new Set<string>();
  const capture = { signal, capture: true };

  function finishSelection() {
    window.clearTimeout(timer);
    const value = latest;
    if (!value) return;
    latest = undefined;
    if (
      last &&
      last.node === value.node &&
      last.tail === value.tail &&
      last.start === value.start &&
      last.end === value.end
    )
      return;
    last = value;
    emit({ type: "text_selected", payload: { region: value.region, characterCount: value.size } });
  }
  function trackSelection() {
    const value = selected();
    if (!value.size) {
      finishSelection();
      last = undefined;
      return;
    }
    if (!pointer && performance.now() > selectionUntil) return;
    latest = value;
    if (!pointer) {
      window.clearTimeout(timer);
      timer = window.setTimeout(finishSelection, 175);
    }
  }
  document.addEventListener(
    "pointerdown",
    () => {
      pointer = true;
    },
    capture
  );
  window.addEventListener(
    "pointerup",
    () => {
      pointer = false;
      selectionUntil = performance.now() + 200;
      trackSelection();
    },
    capture
  );
  window.addEventListener(
    "pointercancel",
    () => {
      pointer = false;
      finishSelection();
    },
    capture
  );
  document.addEventListener("selectionchange", trackSelection, capture);
  document.addEventListener("select", trackSelection, capture);
  document.addEventListener(
    "copy",
    (event) => {
      trackSelection();
      finishSelection();
      const info = selected(event.target);
      emit({ type: "text_copied", payload: { region: info.region, characterCount: info.size } });
    },
    capture
  );
  document.addEventListener(
    "cut",
    (event) => {
      trackSelection();
      finishSelection();
      const info = selected(event.target);
      emit({ type: "text_cut", payload: { region: info.region, characterCount: info.size } });
    },
    capture
  );
  document.addEventListener(
    "paste",
    (event) => {
      const text = event.clipboardData?.getData("text/plain") ?? "";
      emit({
        type: "text_pasted",
        payload: { region: region(event.target), text, characterCount: text.length }
      });
    },
    capture
  );
  document.addEventListener(
    "contextmenu",
    (event) => {
      emit({ type: "context_menu_opened", payload: { region: region(event.target) } });
    },
    capture
  );
  document.addEventListener(
    "visibilitychange",
    () => {
      if (document.hidden && hiddenAt === undefined) {
        hiddenAt = performance.now();
        emit({ type: "page_hidden", payload: { visibilityState: "hidden" } });
      } else if (!document.hidden && hiddenAt !== undefined) {
        emit({
          type: "page_visible",
          payload: {
            visibilityState: "visible",
            durationMs: Math.round(performance.now() - hiddenAt)
          }
        });
        hiddenAt = undefined;
      }
    },
    { signal }
  );
  window.addEventListener(
    "blur",
    () => {
      screenKeys.clear();
      pointer = false;
      finishSelection();
      if (blurredAt !== undefined) return;
      blurredAt = performance.now();
      emit({ type: "window_blurred", payload: { focused: false } });
    },
    { signal }
  );
  window.addEventListener(
    "focus",
    () => {
      if (blurredAt === undefined) return;
      emit({
        type: "window_focused",
        payload: { focused: true, durationMs: Math.round(performance.now() - blurredAt) }
      });
      blurredAt = undefined;
    },
    { signal }
  );

  function screen(event: KeyboardEvent) {
    const shortcut = screenshot(event);
    const key = event.code || event.key;
    if (event.type === "keyup" && screenKeys.delete(key)) return;
    if (!shortcut || event.repeat) return;
    if (event.type === "keydown") screenKeys.add(key);
    const now = performance.now();
    if (now - screenTime < 350) return;
    screenTime = now;
    emit({ type: "screenshot_suspected", payload: { method: "shortcut", shortcut } });
  }
  window.addEventListener(
    "keydown",
    (event) => {
      if (event.shiftKey || ((event.ctrlKey || event.metaKey) && event.code === "KeyA"))
        selectionUntil = performance.now() + 300;
      screen(event);
      if (event.repeat) return;
      const payload = developerTools(event);
      if (payload) raiseDev(payload);
    },
    capture
  );
  window.addEventListener("keyup", screen, capture);

  function raiseDev(payload: DeveloperTools) {
    const now = performance.now();
    if (now - devTime < 1800) return;
    devTime = now;
    emit({ type: "devtools_suspected", payload });
  }
  const geometry = window.setInterval(() => {
    if (document.hidden || !outerWidth || !outerHeight) return;
    const [width, height] = gap();
    baseline = [Math.min(width, baseline[0]), Math.min(height, baseline[1])];
    const dx = width - baseline[0],
      dy = height - baseline[1];
    if (geometryOpen) {
      if (dx < 80 && dy < 80) geometryOpen = false;
    } else if (dx >= 135 || dy >= 135) {
      geometryOpen = true;
      raiseDev({ method: "geometry", reason: dx >= dy ? "width_gap" : "height_gap" });
    }
  }, 350);
  signal.addEventListener(
    "abort",
    () => {
      window.clearInterval(geometry);
      window.clearTimeout(timer);
    },
    { once: true }
  );
}
