<script lang="ts">
  import { getContext } from "svelte";
  import { protectedContent, shield } from "../session/protection";
  const protectedNow = getContext<(() => boolean) | undefined>(protectedContent);
  const scope = $props.id();
  import { tick } from "svelte";
  import { Cancel01Icon, DragDropVerticalIcon } from "$lib/icons/ui";
  import type { Presentation } from "$lib/ts/backend/questions";
  import Icon from "../Icon.svelte";
  import ChoiceView from "../ChoiceView.svelte";
  import { gesture, type Drag } from "./gesture.svelte";
  import { assign, type Associations } from "./response";

  let {
    view,
    pairs,
    token,
    attemptId,
    locked,
    change
  }: {
    view: Presentation;
    pairs: Associations;
    token: string;
    attemptId?: string;
    locked: boolean;
    change: (pairs: Associations) => void;
  } = $props();
  let board: HTMLDivElement;
  let picked = $state("");
  let announcement = $state("");
  const zones = $derived([{ id: "", text: "Без категории" }, ...view.categories]);
  const pointer = gesture(
    () => locked,
    (d) => {
      const zone = target(d);
      if (zone !== undefined) place(d.id, zone);
      picked = "";
    }
  );
  const active = $derived(pointer.drag?.id || picked);
  const over = $derived(pointer.drag ? target(pointer.drag) : undefined);
  function target({ x, y }: Drag) {
    const zone = document.elementFromPoint(x, y)?.closest<HTMLElement>("[data-zone]");
    return zone && board.contains(zone) ? zone.dataset.zone : undefined;
  }
  function place(id: string, zone: string) {
    if (locked || !id) return;
    picked = "";
    if ((pairs[id] ?? "") === zone) return;
    change(assign(pairs, id, zone));
    announcement =
      "Перемещено в группу «" + (zones.find((c) => c.id === zone)?.text || zones.findIndex((c) => c.id === zone)) + "»";
    void tick().then(() =>
      Array.from(board.querySelectorAll<HTMLButtonElement>("[data-item]"))
        .find((b) => b.dataset.item === id)
        ?.focus({ preventScroll: true })
    );
  }
</script>

<p class="quiet" role="status">
  {picked
    ? "Выберите группу для переноса или нажмите на элемент ещё раз"
    : "Перетащите элемент в группу или выберите элемент и затем группу"}
</p>
<span class="visually-hidden" id={scope + "-select"}>Выбрать</span>
<span class="visually-hidden" id={scope + "-move"}>Перенести в группу</span>
<div class="board" bind:this={board}>
  {#each zones as category, k (category.id)}
    {@const items = view.items.filter((item) => (pairs[item.id] ?? "") === category.id)}
    {@const available = !!active && (pairs[active] ?? "") !== category.id}
    <section data-zone={category.id} class:available class:target={available && over === category.id}>
      <header>
        <ChoiceView labelId={scope + "-zone-" + k} option={category} {token} {attemptId} />
        <small>{items.length}</small>
        <button
          type="button"
          class="drop"
          disabled={!picked || !available}
          aria-label={protectedNow?.() ? undefined : "Перенести в группу " + (category.text || k)}
          aria-labelledby={protectedNow?.() ? scope + "-move " + scope + "-zone-" + k : undefined}
          onclick={() => place(picked, category.id)}
        ></button>
      </header>
      <div class="items">
        {#each items as item (item.id)}
          <div class="item" class:selected={active === item.id}>
            <button
              type="button"
              class="grip"
              data-item={item.id}
              aria-pressed={active === item.id}
              aria-label={protectedNow?.()
                ? undefined
                : "Выбрать " + (item.text || "элемент " + (view.items.indexOf(item) + 1))}
              aria-labelledby={protectedNow?.() ? scope + "-select " + scope + "-item-" + item.id : undefined}
              title="Перетащить или выбрать"
              onpointerdown={(e) => pointer.start(e, item.id)}
              {...pointer.events}
              onclick={(e) => {
                if (pointer.click(e)) picked = picked === item.id ? "" : item.id;
              }}
              onkeydown={(e) => {
                if (e.key === "Escape") picked = "";
              }}
            >
              <Icon data={DragDropVerticalIcon} size={19} />
            </button>
            <ChoiceView labelId={scope + "-item-" + item.id} option={item} {token} {attemptId} />
            {#if category.id}<button
                type="button"
                class="back"
                title="Вернуть без категории"
                aria-label="Вернуть без категории"
                onclick={() => place(item.id, "")}><Icon data={Cancel01Icon} size={16} /></button
              >{/if}
          </div>
        {/each}
        {#if !items.length}<small>{category.id ? "Перенесите сюда элементы" : "Все элементы распределены"}</small>{/if}
      </div>
    </section>
  {/each}
</div>
{#if pointer.drag}
  <div class="ghost" aria-hidden="true" style:top={pointer.drag.y + "px"} style:left={pointer.drag.x + "px"}>
    {view.items.find((item) => item.id === active)?.text || "Элемент"}
  </div>
{/if}
<span class="announcement" role="status"
  >{#if protectedNow?.()}<span use:shield={{ text: announcement }}></span>{:else}{announcement}{/if}</span
>

<style>
  .board {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(100%, 17rem), 1fr));
    gap: 1rem;
  }
  section {
    position: relative;
    min-width: 0;
    background: var(--editor-surface);
    border: 1px dashed var(--border-strong);
    border-radius: var(--radius-large);
    padding: 0.75rem;
  }
  section:first-child {
    grid-column: 1/-1;
    background: var(--surface);
  }
  section.available {
    border-color: var(--primary);
  }
  section.target,
  section:has(.drop:enabled:is(:hover, :focus-visible)) {
    background: var(--primary-tint);
    outline: 2px solid var(--primary);
    outline-offset: -2px;
  }
  header {
    display: flex;
    align-items: center;
    gap: 0.5rem;
    font-weight: 600;
    min-height: 1.75rem;
  }
  header small {
    margin-left: auto;
    font-variant-numeric: tabular-nums;
  }
  .drop {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    border: 0;
    background: transparent !important;
    transform: none !important;
  }
  .drop:enabled {
    z-index: 1;
  }
  .drop:disabled {
    pointer-events: none;
  }
  .items {
    display: flex;
    flex-direction: column;
    gap: 0.5rem;
    margin-top: 0.75rem;
    min-height: 3rem;
  }
  section:first-child .items {
    flex-direction: row;
    flex-wrap: wrap;
  }
  .items small {
    margin: auto;
    pointer-events: none;
  }
  .item {
    display: flex;
    align-items: center;
    position: relative;
    min-width: 0;
    max-width: 100%;
    padding-right: 0.75rem;
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius);
    overflow-wrap: anywhere;
  }
  .item.selected {
    border-color: var(--primary);
    box-shadow: inset 0 0 0 1px var(--primary);
    background: var(--primary-tint);
  }
  .grip,
  .back {
    border: 0;
    padding: 0;
    min-height: 2.75rem;
    width: 2.25rem;
    flex: none;
    color: var(--muted);
    background: transparent;
  }
  .grip {
    cursor: grab;
    touch-action: none;
    user-select: none;
    transform: none !important;
  }
  .grip::after {
    content: "";
    position: absolute;
    inset: 0;
    touch-action: none;
  }
  .grip:active {
    cursor: grabbing;
  }
  .item:has(.grip:enabled:hover) {
    border-color: var(--primary-border);
  }
  .back {
    position: relative;
    margin-left: auto;
    margin-right: -0.5rem;
  }
  .board :global(:is(a, audio)) {
    position: relative;
  }
  .ghost {
    position: fixed;
    z-index: 10;
    pointer-events: none;
    transform: translate(0.75rem, -50%);
    padding: 0.625rem 1rem;
    background: var(--primary);
    color: white;
    max-width: 16rem;
    border-radius: var(--radius);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .announcement {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip-path: inset(50%);
  }
  @media (width < 38rem) {
    .board {
      gap: 0.625rem;
    }
    section {
      padding: 0.5rem;
    }
    .items {
      gap: 0.375rem;
      margin-top: 0.5rem;
    }
    .item {
      padding-right: 0.5rem;
      font-size: 0.9375rem;
    }
    .grip {
      width: 1.875rem;
    }
    .back {
      margin-right: 0;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    section,
    .item {
      transition:
        background-color var(--motion-color),
        border-color var(--motion-color);
    }
    .item {
      animation: appear var(--motion-move);
    }
    @keyframes appear {
      from {
        opacity: 0.5;
        transform: translateY(0.25rem);
      }
    }
  }
</style>
