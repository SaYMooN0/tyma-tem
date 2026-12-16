<script lang="ts">
  import { tick } from "svelte";
  import { ArrowUp01Icon, ArrowDown01Icon, DragDropVerticalIcon } from "$lib/icons/ui";
  import type { Choice } from "$lib/ts/backend/questions";
  import Icon from "../Icon.svelte";
  import ChoiceView from "../ChoiceView.svelte";
  import { gesture, type Drag } from "./gesture.svelte";
  import { moveItem } from "./response";

  let {
    order,
    choices,
    token,
    attemptId,
    locked,
    change
  }: {
    order: string[];
    choices: Choice[];
    token: string;
    attemptId?: string;
    locked: boolean;
    change: (order: string[]) => void;
  } = $props();
  let list: HTMLOListElement;
  let picked = $state("");
  let announcement = $state("");
  const options = $derived(new Map(choices.map((c) => [c.id, c])));
  const pointer = gesture(
    () => locked,
    (d) => {
      const index = target(d);
      if (index >= 0) move(order.indexOf(d.id), index);
      picked = "";
    }
  );
  const source = $derived(pointer.drag ? order.indexOf(pointer.drag.id) : -1);
  const destination = $derived(pointer.drag ? target(pointer.drag) : -1);
  const shift = $derived.by(() =>
    source >= 0 ? list.children[source].getBoundingClientRect().height + parseFloat(getComputedStyle(list).rowGap) : 0
  );

  function target({ x, y, id }: Drag) {
    const bounds = list.getBoundingClientRect();
    if (x < bounds.left || x > bounds.right || y < bounds.top - 12 || y > bounds.bottom + 12) return -1;
    let index = 0;
    for (const [i, row] of Array.from(list.children).entries()) {
      const rect = row.getBoundingClientRect();
      if (y < rect.top + rect.height / 2) break;
      if (order[i] !== id) index++;
    }
    return index;
  }
  function offset(i: number) {
    if (source < 0 || destination < 0) return 0;
    if (i === source) {
      const rect = list.children[destination].getBoundingClientRect();
      const start = list.children[i].getBoundingClientRect();
      return destination > source ? rect.bottom - start.bottom : rect.top - start.top;
    }
    if (i > source && i <= destination) return -shift;
    if (i < source && i >= destination) return shift;
    return 0;
  }
  function move(from: number, to: number) {
    const next = moveItem(order, from, to);
    if (locked || next === order) return;
    picked = "";
    announcement = "Элемент " + (from + 1) + " перемещён на место " + (to + 1);
    change(next);
    void tick().then(() => list.children[to]?.querySelector("button")?.focus({ preventScroll: true }));
  }
  function choose(id: string, index: number) {
    if (picked && picked !== id) move(order.indexOf(picked), index);
    else picked = picked ? "" : id;
  }
</script>

<p class="quiet">{picked ? "Выберите новое место в списке" : "Перетащите за ручку или используйте стрелки"}</p>
<ol bind:this={list}>
  {#each order as id, i (id)}
    {@const option = options.get(id)}
    <li>
      <div
        class="row"
        class:picked={picked === id || source === i}
        class:insertion={source === i && destination >= 0}
        style:transform={"translateY(" + offset(i) + "px)"}
      >
        <button
          class="grip"
          type="button"
          aria-pressed={picked === id}
          title="Перетащить или выбрать место"
          aria-label={"Переместить элемент " + (i + 1)}
          onpointerdown={(e) => pointer.start(e, id)}
          {...pointer.events}
          onclick={(e) => {
            if (pointer.click(e)) choose(id, i);
          }}
          onkeydown={(e) => {
            if (e.key === "Escape") picked = "";
            if (e.key === "ArrowUp" || e.key === "ArrowDown") {
              e.preventDefault();
              move(i, i + (e.key === "ArrowUp" ? -1 : 1));
            }
          }}><Icon data={DragDropVerticalIcon} size={22} /></button
        >
        <strong>{i + 1}</strong>
        <div>
          {#if option}<ChoiceView {option} {token} {attemptId} />{/if}
        </div>
        <button type="button" title="Поднять" aria-label="Поднять" disabled={i === 0} onclick={() => move(i, i - 1)}
          ><Icon data={ArrowUp01Icon} /></button
        >
        <button
          type="button"
          title="Опустить"
          aria-label="Опустить"
          disabled={i === order.length - 1}
          onclick={() => move(i, i + 1)}><Icon data={ArrowDown01Icon} /></button
        >
      </div>
    </li>
  {/each}
</ol>
{#if pointer.drag}
  <div class="ghost" aria-hidden="true" style:top={pointer.drag.y + "px"} style:left={pointer.drag.x + "px"}>
    {options.get(pointer.drag.id)?.text || "Элемент " + (source + 1)}
  </div>
{/if}
<span class="announcement" role="status">{announcement}</span>

<style>
  ol {
    display: grid;
    gap: 0.5rem;
    list-style: none;
    padding: 0;
    margin: 0;
  }
  li {
    min-width: 0;
  }
  .row {
    display: grid;
    align-items: center;
    grid-template-columns: auto 2rem minmax(0, 1fr) auto auto;
    gap: 0.25rem;
    padding: 0.5rem;
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
    background: var(--surface);
  }
  .row.picked {
    background: var(--primary-tint);
    border-color: var(--primary);
  }
  .row.insertion {
    outline: 2px dashed var(--primary);
    outline-offset: -2px;
  }
  button {
    padding: 0;
    width: 2.5rem;
    min-height: 2.5rem;
    border: 0;
    background: transparent;
  }
  button:disabled {
    opacity: 0.35;
  }
  .grip {
    cursor: grab;
    touch-action: none;
    user-select: none;
    color: var(--muted);
  }
  .grip:active {
    cursor: grabbing;
  }
  strong {
    color: var(--muted);
    font-variant-numeric: tabular-nums;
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
  @media (prefers-reduced-motion: no-preference) {
    .row {
      transition:
        transform var(--motion-move),
        background-color var(--motion-color);
    }
  }
</style>
