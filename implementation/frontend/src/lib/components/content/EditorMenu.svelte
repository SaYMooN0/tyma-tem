<script lang="ts">
  import { onMount } from "svelte";
  import type { Snippet } from "svelte";

  interface Props {
    anchor: HTMLButtonElement;
    label: string;
    onClose: (restoreFocus: boolean) => void;
    children: Snippet;
    role?: "menu" | "dialog";
    width?: number;
    align?: "start" | "center" | "end";
    initialFocus?: string;
    radial?: boolean;
    open?: boolean;
  }

  let {
    anchor,
    label,
    onClose,
    children,
    role = "menu",
    width = 218,
    align = "start",
    initialFocus = "button:not(:disabled)",
    radial = false,
    open = true
  }: Props = $props();
  let menu: HTMLDivElement;

  function place() {
    const edge = 8;
    const gap = 5;
    const point = anchor.getBoundingClientRect();
    const panel = anchor.closest<HTMLElement>(".panel-scroll");
    const area = panel?.getBoundingClientRect();
    if (!point.width || (area && (point.bottom <= area.top || point.top >= area.bottom))) {
      onClose(false);
      return;
    }
    const fittedWidth = Math.min(width, innerWidth - 2 * edge);
    const x =
      align === "end"
        ? point.right - fittedWidth
        : align === "center"
          ? point.left + (point.width - fittedWidth) / 2
          : point.left;
    menu.style.width = `${fittedWidth}px`;
    menu.style.left = `${Math.max(edge, Math.min(x, innerWidth - fittedWidth - edge))}px`;

    const below = innerHeight - edge - point.bottom - gap;
    const above = point.top - edge - gap;
    const desiredHeight = menu.scrollHeight + 2;
    const opensBelow = desiredHeight <= below || below >= above;
    menu.style.maxHeight = `${Math.max(0, opensBelow ? below : above)}px`;
    menu.style.top = `${opensBelow ? point.bottom + gap : point.top - gap - menu.offsetHeight}px`;
  }

  $effect(() => {
    if (radial && open) menu.querySelector<HTMLElement>(initialFocus)?.focus({ preventScroll: true });
  });

  onMount(() => {
    if (radial) return;
    menu.showPopover();
    place();
    menu.querySelector<HTMLElement>(initialFocus)?.focus({ preventScroll: true });
    const observer = new ResizeObserver(place);
    observer.observe(menu);
    observer.observe(anchor);
    const panel = anchor.closest(".panel-scroll");
    if (panel) observer.observe(panel);
    window.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    return () => {
      observer.disconnect();
      window.removeEventListener("scroll", place, true);
      window.removeEventListener("resize", place);
    };
  });

  function navigate(event: KeyboardEvent) {
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      onClose(true);
      return;
    }
    const forward = event.key === "ArrowDown" || (radial && event.key === "ArrowRight");
    const backward = event.key === "ArrowUp" || (radial && event.key === "ArrowLeft");
    if (role !== "menu" || (!forward && !backward && event.key !== "Home" && event.key !== "End")) return;
    const items = [
      ...menu.querySelectorAll<HTMLButtonElement>(
        '[role="menuitem"], [role="menuitemradio"], [role="menuitemcheckbox"]'
      )
    ];
    if (!items.length) return;
    event.preventDefault();
    const index = items.findIndex((item) => item === document.activeElement);
    const next =
      event.key === "Home"
        ? 0
        : event.key === "End"
          ? items.length - 1
          : (index + (forward ? 1 : -1) + items.length) % items.length;
    items[next].focus();
  }
</script>

<svelte:window
  onpointerdown={(event) => {
    if (!open || !(event.target instanceof Node)) return;
    if (!menu.contains(event.target) && !anchor.contains(event.target)) {
      onClose(false);
    }
  }}
/>

<div
  class="editor-menu"
  class:radial
  inert={!open}
  {role}
  aria-label={label}
  tabindex="-1"
  popover={radial ? undefined : "manual"}
  style:--menu-width={`${width}px`}
  bind:this={menu}
  onkeydown={navigate}
  onfocusout={(event) => {
    if (
      open &&
      event.relatedTarget instanceof Node &&
      !menu.contains(event.relatedTarget) &&
      !anchor.contains(event.relatedTarget)
    ) {
      onClose(false);
    }
  }}
>
  {@render children()}
</div>

<style>
  .editor-menu {
    position: fixed;
    inset: auto;
    overflow: auto;
    padding: 0.25rem;
    margin: 0;
    border: 0.0625rem solid var(--border-strong);
    border-radius: var(--radius-small);
    background: var(--surface);
    color: var(--text);
    box-shadow: 0 0.375rem 1.25rem #172b4d21;
  }
  .radial {
    position: relative;
    width: min(100%, var(--menu-width));
    margin-inline: auto;
    overflow: visible;
    padding: 0;
    border: 0;
    background: transparent;
    box-shadow: none;
    container-type: inline-size;
    pointer-events: none;
  }
</style>
