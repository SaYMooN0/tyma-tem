<script lang="ts">
  import Icon from "./Icon.svelte";
  import { HelpCircleIcon } from "$lib/icons/ui";

  let { label, text }: { label: string; text: string } = $props();
  const id = $props.id();
  let trigger: HTMLButtonElement;
  let tooltip: HTMLSpanElement;
  let open = $state(false);
  let below = $state(false);

  function position() {
    const rect = trigger.getBoundingClientRect();
    const { clientWidth, clientHeight } = document.documentElement;
    const margin = 8;
    const gap = 6;
    const { offsetWidth: width, offsetHeight: height } = tooltip;
    const center = rect.left + rect.width / 2;
    const left = Math.max(margin, Math.min(center - width / 2, clientWidth - width - margin));
    const placeBelow = rect.top < height + gap + margin && rect.top < clientHeight - rect.bottom;
    below = placeBelow;
    tooltip.style.top = (placeBelow ? rect.bottom + gap : rect.top - gap - height) + "px";
    tooltip.style.left = left + "px";
    tooltip.style.setProperty("--arrow", center - left + "px");
  }

  $effect(() => {
    if (!open) return;
    const bubble = tooltip;
    bubble.showPopover();
    position();
    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) open = false;
    });
    observer.observe(trigger);
    window.addEventListener("resize", position);
    window.addEventListener("scroll", position, true);
    return () => {
      observer.disconnect();
      window.removeEventListener("resize", position);
      window.removeEventListener("scroll", position, true);
      if (bubble.matches(":popover-open")) bubble.hidePopover();
    };
  });
</script>

<span
  class="hint"
  role="presentation"
  onpointerenter={() => (open = true)}
  onpointerleave={() => {
    if (!trigger.matches(":focus-visible")) open = false;
  }}
>
  <button
    bind:this={trigger}
    type="button"
    aria-label={"Подробнее о настройке «" + label + "»"}
    aria-describedby={id}
    onfocus={() => (open = true)}
    onblur={() => (open = false)}
    onclick={() => (open = true)}
  >
    <Icon data={HelpCircleIcon} size={17} strokeWidth={1.75} />
  </button>
  <span
    {id}
    bind:this={tooltip}
    class:below
    popover="auto"
    onbeforetoggle={(event) => {
      if (event.newState === "closed") open = false;
    }}
    role="tooltip">{text}</span
  >
</span>

<style>
  .hint {
    display: inline-flex;
    align-items: center;
  }
  .hint button {
    min-height: 1.5rem;
    width: 1.5rem;
    padding: 0;
    border: none;
    background: transparent;
    color: var(--muted);
  }
  .hint button:enabled:hover,
  .hint button:focus-visible {
    color: var(--primary);
    background: var(--primary-tint);
  }
  .hint button:enabled:active {
    transform: none;
  }
  [role="tooltip"] {
    position: fixed;
    inset: auto;
    width: min(18rem, 100vw - 1rem);
    padding: 0.75rem 0.875rem;
    margin: 0;
    border: 0;
    border-radius: var(--radius);
    overflow: visible;
    background: var(--text);
    color: var(--surface);
    font-size: 0.875rem;
    font-weight: 450;
    line-height: 1.45;
  }
  [role="tooltip"]::before {
    position: absolute;
    inset: 100% 0 auto;
    height: 0.5rem;
    content: "";
  }
  [role="tooltip"]::after {
    position: absolute;
    top: 100%;
    left: calc(var(--arrow) - 0.375rem);
    border: 0.375rem solid transparent;
    border-bottom: 0;
    border-top-color: var(--text);
    content: "";
  }
  .below::before {
    inset: auto 0 100%;
  }
  .below::after {
    top: auto;
    bottom: 100%;
    border-top: 0;
    border-bottom: 0.375rem solid var(--text);
  }
  @media (prefers-reduced-motion: no-preference) {
    .hint:hover:not(:focus-within) [role="tooltip"]:popover-open {
      animation: reveal var(--motion-color) var(--tooltip-delay) backwards;
    }
    @keyframes reveal {
      from {
        opacity: 0;
        visibility: hidden;
      }
    }
  }
</style>
