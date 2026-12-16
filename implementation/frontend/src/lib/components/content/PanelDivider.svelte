<script lang="ts">
  import { panelLabels } from "./panel-layout.svelte";
  import type { PanelLayout } from "./panel-layout.svelte";

  interface Props {
    layout: PanelLayout;
    index: number;
  }

  let { layout, index }: Props = $props();
  let starting: { pointer: number; x: number; widths: number[]; available: number } | undefined;

  function start(event: PointerEvent & { currentTarget: HTMLDivElement }) {
    if (event.button !== 0 || !layout.available) return;
    starting = {
      pointer: event.pointerId,
      x: event.clientX,
      widths: layout.widths,
      available: layout.available
    };
    event.currentTarget.setPointerCapture(event.pointerId);
  }

  function move(event: PointerEvent) {
    if (starting?.pointer !== event.pointerId || starting.available !== layout.available) return;
    layout.resize(index, starting.widths, event.clientX - starting.x);
  }
</script>

<!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions (A movable ARIA separator is a keyboard-operated window splitter.) -->
<div
  class="divider"
  role="separator"
  tabindex="0"
  aria-orientation="vertical"
  aria-label={`Ширина панелей «${panelLabels[layout.visible[index]]}» и «${panelLabels[layout.visible[index + 1]]}»`}
  aria-valuemin={Math.round(layout.minimum)}
  aria-valuemax={Math.round(layout.widths[index] + layout.widths[index + 1] - layout.minimum)}
  aria-valuenow={Math.round(layout.widths[index])}
  onpointerdown={start}
  onpointermove={move}
  onlostpointercapture={() => (starting = undefined)}
  onkeydown={(event) => {
    if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
    event.preventDefault();
    layout.resize(index, layout.widths, event.key === "ArrowLeft" ? -16 : 16);
  }}
></div>

<style>
  .divider {
    position: relative;
    display: grid;
    flex: 0 0 0.75rem;
    place-items: center;
    touch-action: none;
    cursor: col-resize;
  }
  .divider::after {
    width: 0.1875rem;
    height: 1.8125rem;
    border-radius: 0.375rem;
    background: var(--border-strong);
    content: "";
    pointer-events: none;
  }
  .divider:hover::after,
  .divider:focus-visible::after,
  .divider:active::after {
    background: var(--primary);
  }
</style>
