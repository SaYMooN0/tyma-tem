<script lang="ts">
  import { getContext } from "svelte";
  import { protectedContent } from "../session/protection";
  const protectedNow = getContext<(() => boolean) | undefined>(protectedContent);
  const scope = $props.id();
  import { Delete02Icon } from "$lib/icons/ui";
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
  type Point = { x: number; y: number };
  let board: HTMLDivElement;
  let points = $state<Record<string, Point>>({});
  let picked = $state("");
  const left = $derived(new Set(view.items.map((item) => item.id)));
  const active = $derived(left.has(picked) ? picked : Object.keys(pairs).find((key) => pairs[key] === picked));
  const pointer = gesture(
    () => locked,
    (d) => {
      const end = target(d);
      if (end) connect(d.id, end);
      picked = "";
    }
  );
  const over = $derived(pointer.drag ? target(pointer.drag) : "");
  const trail = $derived(
    pointer.drag && points[pointer.drag.id] ? path(points[pointer.drag.id], relative(pointer.drag)) : ""
  );

  function target({ x, y, id }: Drag) {
    const zone = document.elementFromPoint(x, y)?.closest<HTMLElement>("[data-node]");
    const end = zone?.dataset.node;
    return zone && board.contains(zone) && end && left.has(end) !== left.has(id) ? end : "";
  }
  function connect(a: string, b: string) {
    if (locked || left.has(a) === left.has(b)) return;
    change(left.has(a) ? assign(pairs, a, b, true) : assign(pairs, b, a, true));
    picked = "";
  }
  function choose(id: string) {
    if (picked && left.has(id) !== left.has(picked)) connect(picked, id);
    else picked = picked === id ? "" : id;
  }
  function remove(id: string) {
    if (!locked && pairs[id]) change(assign(pairs, id));
    picked = "";
  }
  function keys(event: KeyboardEvent, id: string) {
    if (event.key === "Escape") picked = "";
    if (event.key === "Delete" || event.key === "Backspace") {
      event.preventDefault();
      const key = left.has(id) ? id : Object.keys(pairs).find((key) => pairs[key] === id);
      if (key) remove(key);
    }
  }
  function path(a: Point, b: Point) {
    const mid = (a.x + b.x) / 2;
    return "M " + a.x + " " + a.y + " C " + mid + " " + a.y + " " + mid + " " + b.y + " " + b.x + " " + b.y;
  }
  function relative({ x, y }: Point) {
    const rect = board.getBoundingClientRect();
    return { x: x - rect.left, y: y - rect.top };
  }
  $effect(() => {
    // Each question is keyed by its option IDs. Resizing any row can shift the other dots.
    const nodes = Array.from(board.querySelectorAll<HTMLElement>("[data-node]"));
    function measure() {
      const next: Record<string, Point> = {};
      for (const node of nodes) {
        const dot = node.querySelector(".dot")?.getBoundingClientRect();
        if (node.dataset.node && dot)
          next[node.dataset.node] = relative({ x: dot.left + dot.width / 2, y: dot.top + dot.height / 2 });
      }
      points = next;
    }
    const observer = new ResizeObserver(measure);
    observer.observe(board);
    nodes.forEach((node) => observer.observe(node));
    measure();
    return () => observer.disconnect();
  });
</script>

<div class="instruction">
  <p class="quiet" role="status">
    {picked
      ? "Выберите элемент в другой колонке"
      : "Потяните за точку или выберите по одному элементу в каждой колонке"}
  </p>
  {#if active && pairs[active]}<button type="button" class="remove" onclick={() => active && remove(active)}
      ><Icon data={Delete02Icon} />Удалить связь</button
    >
  {:else}<small>{Object.keys(pairs).length} из {view.items.length}</small>{/if}
</div>
<div class="board" bind:this={board}>
  {#each [view.items, view.choices] as options, column}
    <div class="column">
      {#each options as option, i (option.id)}
        {@const id = option.id}
        {@const key = column === 0 ? id : Object.keys(pairs).find((k) => pairs[k] === id)}
        {@const paired = !!key && !!pairs[key]}
        {@const number = key ? view.items.findIndex((item) => item.id === key) + 1 : 0}
        <div
          data-node={id}
          class:right={column === 1}
          class:paired
          class:active={picked === id || (paired && active === key) || pointer.drag?.id === id || over === id}
        >
          <ChoiceView labelId={scope + "-" + column + "-" + i} {option} {token} {attemptId} />
          <button
            type="button"
            class="point"
            aria-pressed={picked === id}
            aria-label={protectedNow?.()
              ? undefined
              : (option.text || "Элемент " + (i + 1)) + (paired ? ", пара " + number : "")}
            aria-labelledby={protectedNow?.()
              ? scope + "-" + column + "-" + i + (paired ? " " + scope + "-pair-" + number : "")
              : undefined}
            title="Соединить или выделить пару"
            onpointerdown={(e) => pointer.start(e, id)}
            {...pointer.events}
            onclick={(e) => {
              if (pointer.click(e)) choose(id);
            }}
            onkeydown={(e) => keys(e, id)}
          >
            {#if paired && column === 0}<span id={scope + "-pair-" + number} class="visually-hidden">Пара {number}</span
              >{/if}
            <span class="dot">{paired ? number : ""}</span>
          </button>
        </div>
      {/each}
    </div>
  {/each}
  <svg>
    {#each Object.entries(pairs) as [id, end] (id)}
      {#if points[id] && points[end]}
        {@const curve = path(points[id], points[end])}
        <path d={curve} class:highlight={active === id} class="line" />
        <path
          d={curve}
          class="hit"
          role="button"
          aria-label={"Выбрать связь " + (view.items.findIndex((item) => item.id === id) + 1)}
          tabindex={locked ? -1 : 0}
          aria-pressed={active === id}
          aria-disabled={locked}
          onclick={() => {
            if (!locked) picked = active === id ? "" : id;
          }}
          onkeydown={(event) => {
            if (locked) return;
            if ([" ", "Enter"].includes(event.key)) {
              event.preventDefault();
              picked = active === id ? "" : id;
            }
            keys(event, id);
          }}
        />
      {/if}
    {/each}
    {#if trail}<path class="trail" d={trail} />{/if}
  </svg>
</div>

<style>
  .instruction {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 0.5rem;
    min-height: 2.5rem;
  }
  .instruction small,
  .remove {
    flex: none;
  }
  .remove {
    color: var(--danger);
    min-height: 2.5rem;
    border: 0;
  }
  .board {
    position: relative;
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    column-gap: 23%;
  }
  .column {
    display: flex;
    flex-direction: column;
    gap: 1rem;
    justify-content: space-around;
    min-width: 0;
  }
  [data-node] {
    position: relative;
    display: flex;
    align-items: center;
    padding: 1rem 1.625rem 1rem 1rem;
    min-height: 4rem;
    border: 1px solid var(--border-strong);
    border-radius: var(--radius-large);
    overflow-wrap: anywhere;
  }
  .right {
    padding: 1rem 1rem 1rem 1.625rem;
  }
  .point {
    display: flex;
    justify-content: flex-end;
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    background: transparent !important;
    border: 0;
    padding: 0;
    transform: none !important;
  }
  .right .point {
    justify-content: flex-start;
  }
  .dot {
    display: grid;
    place-items: center;
    position: relative;
    z-index: 1;
    right: -0.8125rem;
    width: 1.5rem;
    height: 1.5rem;
    border: 0.125rem solid var(--primary);
    border-radius: 50%;
    background: var(--surface);
    touch-action: none;
    user-select: none;
    cursor: crosshair;
    font-size: 0.8125rem;
  }
  .dot::after {
    content: "";
    position: absolute;
    inset: -0.625rem;
  }
  .right .dot {
    right: auto;
    left: -0.8125rem;
  }
  .paired .dot,
  .active .dot {
    background: var(--primary);
    color: white;
  }
  [data-node]:has(.point:enabled:hover) {
    border-color: var(--primary);
  }
  .active {
    border-color: var(--primary);
    box-shadow: inset 0 0 0 1px var(--primary);
    background: var(--primary-tint);
  }
  .board :global(:is(a, audio)) {
    z-index: 1;
    position: relative;
  }
  svg {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    pointer-events: none;
    fill: none;
    stroke: var(--primary);
    stroke-width: 2;
  }
  .hit {
    stroke: transparent;
    stroke-width: 16;
    pointer-events: stroke;
    cursor: pointer;
  }
  .hit:focus-visible {
    stroke: var(--primary);
    stroke-width: 5;
  }

  .hit:hover {
    stroke: color-mix(in srgb, var(--primary) 16%, transparent);
    outline: none;
  }
  .line {
    opacity: 0.72;
  }
  .highlight {
    opacity: 1;
    stroke-width: 4;
  }
  .trail {
    stroke-dasharray: 6 4;
    stroke-width: 3;
  }
  @media (width < 38rem) {
    .board {
      column-gap: 18%;
    }
    .column {
      gap: 0.625rem;
    }
    [data-node] {
      min-height: 3.25rem;
      padding: 0.625rem 1.125rem 0.625rem 0.5rem;
      font-size: 0.875rem;
    }
    .right {
      padding: 0.625rem 0.5rem 0.625rem 1.125rem;
    }
    .instruction {
      align-items: center;
    }
    .remove {
      padding-inline: 0.25rem;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    [data-node],
    .dot {
      transition:
        background-color var(--motion-color),
        border-color var(--motion-color);
    }
    .line {
      transition: stroke-width var(--motion-color);
      animation: appear var(--motion-move);
    }
    @keyframes appear {
      from {
        opacity: 0.2;
      }
    }
  }
</style>
