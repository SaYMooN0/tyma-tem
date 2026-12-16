<script lang="ts" generics="T extends { key:string; label:string; icon?:string; danger?:boolean }">
  import Icon from "$lib/components/Icon.svelte";
  import { ArrowDown01Icon, CheckIcon, MoreHorizontalIcon, Sorting01Icon } from "$lib/icons/ui";

  let {
    label,
    field,
    selected,
    options,
    onpick
  }: {
    label: string;
    field?: { id: string; description: string; invalid: boolean };
    selected?: T;
    options: readonly T[];
    onpick: (option: T, trigger: HTMLButtonElement) => void;
  } = $props();

  const id = $props.id();
  let trigger: HTMLButtonElement;
  let menu: HTMLDivElement;
  let open = $state(false);

  function position() {
    const rect = trigger.getBoundingClientRect();
    const margin = 8;
    const { clientWidth: width, clientHeight: height } = document.documentElement;
    if (rect.top >= height || rect.bottom <= 0) {
      menu.hidePopover();
      return;
    }
    const below = rect.bottom + 4;
    if (field) {
      menu.style.width = rect.width + "px";
      const above = rect.top - menu.offsetHeight - 4;
      menu.style.top = (below + menu.offsetHeight + margin <= height || above < margin ? below : above) + "px";
    } else if (selected) {
      // The sort button is in the page header. Keep it visible even when the options need to scroll.
      menu.style.top = below + "px";
      menu.style.maxHeight = Math.max(0, height - below - margin) + "px";
    } else {
      const above = rect.top - menu.offsetHeight - 4;
      const top = below + menu.offsetHeight + margin <= height ? below : above;
      menu.style.top = Math.max(margin, Math.min(top, height - menu.offsetHeight - margin)) + "px";
    }
    menu.style.left =
      Math.max(margin, Math.min(rect.right - menu.offsetWidth, width - menu.offsetWidth - margin)) + "px";
  }

  function focusOption(index: number) {
    menu.querySelectorAll("button")[index]?.focus({ preventScroll: !selected });
  }

  function toggle(event: ToggleEvent) {
    open = event.newState === "open";
    if (!open) return;
    // The browser hasn't put the popover in the top layer during beforetoggle.
    requestAnimationFrame(() => {
      if (!menu?.matches(":popover-open")) return;
      position();
      const index = options.findIndex((option) => option.key === selected?.key);
      focusOption(Math.max(0, index));
    });
  }

  function dismissOutside(event: MouseEvent) {
    // Assistive activation can fire click without the pointer events used for native light dismissal.
    const path = event.composedPath();
    if (!path.includes(trigger) && !path.includes(menu)) menu.hidePopover();
  }

  $effect(() => {
    if (!open) return;
    document.addEventListener("click", dismissOutside, true);
    window.addEventListener("scroll", position, true);
    window.addEventListener("resize", position);
    return () => {
      document.removeEventListener("click", dismissOutside, true);
      window.removeEventListener("scroll", position, true);
      window.removeEventListener("resize", position);
    };
  });

  function close() {
    menu.hidePopover();
    trigger.focus({ preventScroll: true });
  }
  function navigate(event: KeyboardEvent, index: number) {
    if (event.key === "Tab" || event.key === "Escape") {
      if (event.key === "Escape") event.preventDefault();
      close();
      return;
    }
    const count = options.length;
    const next =
      event.key === "ArrowDown"
        ? (index + 1) % count
        : event.key === "ArrowUp"
          ? (index + count - 1) % count
          : event.key === "Home"
            ? 0
            : event.key === "End"
              ? count - 1
              : -1;
    if (next < 0) return;
    event.preventDefault();
    focusOption(next);
  }
</script>

<button
  type="button"
  class="trigger"
  id={field?.id}
  class:field={!!field}
  class:sort={!!selected && !field}
  aria-describedby={field?.description}
  data-invalid={field?.invalid || undefined}
  onkeydown={(event) => {
    if (!field || !["ArrowDown", "ArrowUp"].includes(event.key)) return;
    event.preventDefault();
    menu.showPopover();
  }}
  class:actions={!selected}
  bind:this={trigger}
  popovertarget={id}
  title={field ? undefined : selected ? "Сортировка" : "Действия"}
  aria-label={field && selected ? label + ", " + selected.label : label}
  aria-haspopup="menu"
  aria-expanded={open}
>
  {#if selected}
    {#if !field}<Icon data={Sorting01Icon} size={19} strokeWidth={1.7} />{/if}
    <span>{selected.label}</span>
    {#if field && selected.icon}<Icon data={selected.icon} size={20} strokeWidth={1.5} />{/if}
    <span class="caret"><Icon data={ArrowDown01Icon} size={16} /></span>
  {:else}
    <Icon data={MoreHorizontalIcon} size={23} />
  {/if}
</button>
<div
  {id}
  bind:this={menu}
  popover="auto"
  role="menu"
  aria-label={selected && !field ? "Сортировка" : label}
  onbeforetoggle={toggle}
>
  {#each options as option, i (option.key)}
    <button
      type="button"
      tabindex="-1"
      role={selected ? "menuitemradio" : "menuitem"}
      aria-checked={selected ? option.key === selected.key : undefined}
      class:remove={option.danger}
      onkeydown={(e) => navigate(e, i)}
      onclick={() => {
        close();
        onpick(option, trigger);
      }}
    >
      {#if selected}
        {option.label}
        {#if field && option.icon}<Icon
            data={option.icon}
            size={20}
            strokeWidth={1.5}
          />{:else if option.key === selected.key}<Icon data={CheckIcon} size={16} />{/if}
      {:else}
        {#if option.icon}<Icon data={option.icon} size={17} strokeWidth={1.75} />{/if}{option.label}
      {/if}
    </button>
  {/each}
</div>

<style>
  button.trigger {
    min-height: 2.5rem;
    color: var(--text);
    font-weight: 500;
  }
  button.sort,
  .sort + [popover] {
    width: 15.75rem;
  }
  button.sort {
    flex: none;
    justify-content: space-between;
    gap: 0.625rem;
    min-height: var(--control-height);
    padding: 0.5rem 0.75rem;
    border-color: var(--border);
    border-radius: var(--control-radius);
    font-size: inherit;
    line-height: inherit;
    white-space: nowrap;
  }
  button.field {
    width: 100%;
    min-height: 2.75rem;
    font-size: 1rem;
    font-weight: 400;
  }
  button.field:is(:hover, [aria-expanded="true"]) {
    border-color: var(--primary);
  }
  button.field[data-invalid] {
    border-color: var(--danger);
  }
  .field + [popover] button {
    min-height: 2.75rem;
    font-size: 1rem;
  }
  .field + [popover] [aria-checked="true"] {
    background: var(--primary-tint);
  }
  .field span:first-of-type,
  .sort span:first-of-type {
    flex: 1;
    text-align: left;
  }
  .sort:hover,
  .sort[aria-expanded="true"] {
    border-color: var(--primary-border);
  }
  .caret {
    display: flex;
    color: var(--muted);
  }
  [aria-expanded="true"] .caret {
    transform: rotate(180deg);
  }
  button.actions {
    position: absolute;
    top: 50%;
    right: 0.75rem;
    translate: 0 -50%;
    width: 2.5rem;
    padding: 0;
    border: 0;
    background: transparent;
    color: var(--muted);
  }
  button.actions:hover,
  button.actions[aria-expanded="true"] {
    background: var(--primary-tint);
    color: var(--primary);
  }
  .trigger:active:not(:disabled),
  [popover] button:active:not(:disabled) {
    background: color-mix(in srgb, var(--primary) 14%, var(--surface));
  }
  [popover] {
    position: fixed;
    inset: auto;
    min-width: min(10rem, calc(100vw - 1rem));
    max-height: calc(100dvh - 1rem);
    padding: 0.25rem;
    margin: 0;
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
    background: var(--surface);
    box-shadow: 0 0.25rem 1rem rgb(18 32 54 / 10%);
    color: var(--text);
    overflow: auto;
  }
  [popover]:popover-open {
    display: grid;
  }
  [popover] button {
    justify-content: space-between;
    width: 100%;
    gap: 0.75rem;
    min-height: 2.25rem;
    padding: 0.5rem 0.75rem;
    border: 0;
    border-radius: var(--radius-small);
    color: var(--text);
    font-weight: 450;
    text-align: left;
  }
  [popover] button[aria-checked="true"] {
    color: var(--primary);
    font-weight: 600;
  }
  [popover] button[role="menuitem"] {
    justify-content: flex-start;
  }
  [popover] button + button.remove {
    border-top: 1px solid var(--border);
    border-radius: 0 0 var(--radius-small) var(--radius-small);
    margin-top: 0.25rem;
  }
  [popover] button.remove {
    justify-content: flex-start;
    color: var(--danger);
    font-weight: 500;
  }
  [popover] button.remove:not(:disabled):hover {
    background: color-mix(in srgb, var(--danger) 7%, var(--surface));
  }
  [popover] button:focus-visible {
    outline-offset: -0.125rem;
    outline-width: 0.125rem;
  }
  @media (prefers-reduced-motion: no-preference) {
    .caret {
      transition: transform var(--motion-move);
    }
    [popover]:popover-open {
      animation: appear var(--motion-enter);
    }
    @keyframes appear {
      from {
        opacity: 0;
        transform: translateY(-0.25rem);
      }
    }
  }
</style>
