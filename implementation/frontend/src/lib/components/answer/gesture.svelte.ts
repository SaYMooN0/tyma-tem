type Point = { x: number; y: number };
export type Drag = Point & { id: string };

// Capture only the grip, so touching text or a media control can still scroll or play.
export function gesture(locked: () => boolean, drop: (drag: Drag) => void) {
  let drag = $state<Drag>();
  let origin: (Drag & { pointer: number }) | undefined;
  let scroller: Element | null = null;
  let suppressClick = false;

  function start(event: PointerEvent & { currentTarget: HTMLElement }, id: string) {
    if (origin || locked() || event.button !== 0 || !event.isPrimary) return;
    suppressClick = false;
    const node = event.currentTarget;
    node.setPointerCapture(event.pointerId);
    origin = { id, pointer: event.pointerId, x: event.clientX, y: event.clientY };
    scroller = node.parentElement;
    while (scroller && !["auto", "scroll"].includes(getComputedStyle(scroller).overflowY))
      scroller = scroller.parentElement;
    scroller ??= document.scrollingElement;
  }
  function move(event: PointerEvent) {
    if (!origin || event.pointerId !== origin.pointer || locked()) return;
    if (!drag && Math.hypot(event.clientX - origin.x, event.clientY - origin.y) < 5) return;
    suppressClick = true;
    drag = { id: origin.id, x: event.clientX, y: event.clientY };
  }
  function cancel() {
    origin = undefined;
    drag = undefined;
  }
  function finish(event: PointerEvent) {
    if (!origin || event.pointerId !== origin.pointer) return;
    if (drag && !locked()) drop({ ...drag, x: event.clientX, y: event.clientY });
    cancel();
  }
  function click(event: MouseEvent) {
    return !locked() && (!suppressClick || !event.detail);
  }

  $effect(() => {
    if (locked()) cancel();
  });
  const active = $derived(Boolean(drag));
  $effect(() => {
    const pane = scroller;
    if (!active || !pane) return;
    let frame: number;
    function scroll() {
      if (!drag || !pane) return;
      const rect = pane === document.scrollingElement ? { top: 0, bottom: innerHeight } : pane.getBoundingClientRect();
      const delta = drag.y - Math.max(rect.top + 36, Math.min(rect.bottom - 36, drag.y));
      if (delta) {
        const previous = pane.scrollTop;
        pane.scrollTop += Math.max(-14, Math.min(14, delta / 3));
        if (pane.scrollTop !== previous) drag = { ...drag };
      }
      frame = requestAnimationFrame(scroll);
    }
    frame = requestAnimationFrame(scroll);
    const escape = (event: KeyboardEvent) => {
      if (event.key === "Escape") cancel();
    };
    window.addEventListener("keydown", escape);
    window.addEventListener("blur", cancel);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("keydown", escape);
      window.removeEventListener("blur", cancel);
    };
  });

  return {
    get drag() {
      return drag;
    },
    start,
    click,
    events: { onpointermove: move, onpointerup: finish, onpointercancel: cancel, onlostpointercapture: cancel }
  };
}
