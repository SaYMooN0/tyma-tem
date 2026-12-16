<script lang="ts">
  import { tick } from "svelte";
  import { Add01Icon, Cancel01Icon, CheckIcon, Delete02Icon, DragDropVerticalIcon } from "$lib/icons/ui";
  import BlockFields from "./BlockFields.svelte";
  import EditorMenu from "./EditorMenu.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import { blockIcons } from "./block-icons";
  import { blockLabels } from "./types";
  import type { BlockType, ContentItem } from "./types";
  import type { QuestionState } from "./question-state.svelte";

  interface Props {
    question: QuestionState;
    visible: boolean;
    onBlockFocus: (id: string) => void;
    onNavigate: (id: string) => void;
  }

  type MenuTarget =
    { type: "insert"; anchor: HTMLButtonElement } | { type: "delete"; id: string; anchor: HTMLButtonElement };
  const radialOptions = [
    { type: "text", column: 0, row: 0 },
    { type: "image", column: 1, row: 1 },
    { type: "audio", column: 1, row: 2 },
    { type: "formula", column: 1, row: 3 },
    { type: "mermaid", column: -1, row: 3 },
    { type: "code", column: -1, row: 2 },
    { type: "file", column: -1, row: 1 }
  ] as const satisfies readonly { type: BlockType; column: number; row: number }[];
  let { question, visible, onBlockFocus, onNavigate }: Props = $props();
  let list: HTMLDivElement;
  let menu = $state.raw<MenuTarget>();
  let drag = $state<{
    item: ContentItem;
    pointer: number;
    x: number;
    y: number;
    active: boolean;
  }>();
  const dragging = $derived(drag?.active ? drag.item.id : "");
  let dropIndex = $state(-1);
  let addButton = $state<HTMLButtonElement>();
  const addMenuOpen = $derived(menu?.type === "insert");

  $effect(() => {
    if (!visible) {
      closeMenu(false);
      cancelDrag();
    }
  });

  function openMenu(target: MenuTarget) {
    if (menu?.anchor === target.anchor) return closeMenu(false);
    menu = target;
  }

  function closeMenu(restoreFocus: boolean) {
    const anchor = menu?.anchor;
    menu = undefined;
    if (restoreFocus) anchor?.focus({ preventScroll: true });
  }

  function dismissDelete(event: PointerEvent | FocusEvent) {
    if (menu?.type === "delete" && event.target instanceof Node && !menu.anchor.parentElement?.contains(event.target))
      closeMenu(false);
  }

  function deleteBlock(id: string) {
    const index = question.items.findIndex((item) => item.id === id);
    closeMenu(false);
    question.remove(id);
    const next = question.items[index] ?? question.items.at(-1);
    if (next) onNavigate(next.id);
    else void tick().then(() => addButton?.focus({ preventScroll: true }));
  }

  function startDrag(event: PointerEvent & { currentTarget: HTMLButtonElement }, item: ContentItem) {
    if (event.button !== 0 || drag) return;
    closeMenu(false);
    event.currentTarget.setPointerCapture(event.pointerId);
    drag = { item, pointer: event.pointerId, x: event.clientX, y: event.clientY, active: false };
  }

  function updateDropIndex() {
    if (!drag?.active) return;
    const bounds = list.getBoundingClientRect();
    const panel = list.parentElement!.getBoundingClientRect();
    if (drag.x < bounds.left || drag.x > bounds.right || drag.y < panel.top || drag.y > panel.bottom) {
      dropIndex = -1;
      return;
    }
    const blocks = list.querySelectorAll<HTMLElement>(":scope > article");
    dropIndex = blocks.length;
    for (const [index, block] of blocks.entries()) {
      const rect = block.getBoundingClientRect();
      if (drag.y < rect.top + rect.height / 2) {
        dropIndex = index;
        break;
      }
    }
  }

  function moveDrag(event: PointerEvent) {
    if (!drag || drag.pointer !== event.pointerId) return;
    if (!drag.active && Math.hypot(event.clientX - drag.x, event.clientY - drag.y) < 4) return;
    drag.active = true;
    drag.x = event.clientX;
    drag.y = event.clientY;
    updateDropIndex();
  }

  function cancelDrag() {
    drag = undefined;
    dropIndex = -1;
  }

  function finishDrag(event: PointerEvent) {
    if (!drag || drag.pointer !== event.pointerId) return;
    updateDropIndex();
    if (drag.active && dropIndex >= 0) question.move(drag.item.id, dropIndex);
    cancelDrag();
  }

  $effect(() => {
    if (!dragging) return;
    const pane = list.parentElement!;
    // Pointer capture keeps the grip active while the list scrolls under it.
    let frame = 0;
    function scrollAtEdge() {
      if (!drag?.active) return;
      const rect = pane.getBoundingClientRect();
      const edge = 32;
      const distance = drag.y - Math.max(rect.top + edge, Math.min(rect.bottom - edge, drag.y));
      if (distance && drag.x >= rect.left && drag.x <= rect.right) {
        pane.scrollTop += Math.max(-12, Math.min(12, distance / 3));
      }
      frame = requestAnimationFrame(scrollAtEdge);
    }
    frame = requestAnimationFrame(scrollAtEdge);

    function wheel(event: WheelEvent) {
      if (event.ctrlKey) return;
      event.preventDefault();
      const unit =
        event.deltaMode === WheelEvent.DOM_DELTA_LINE
          ? 16
          : event.deltaMode === WheelEvent.DOM_DELTA_PAGE
            ? pane.clientHeight
            : 1;
      pane.scrollTop += event.deltaY * unit;
      updateDropIndex();
    }
    window.addEventListener("wheel", wheel, { passive: false, capture: true });
    pane.addEventListener("scroll", updateDropIndex);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("wheel", wheel, true);
      pane.removeEventListener("scroll", updateDropIndex);
    };
  });
</script>

<svelte:window
  onkeydown={(event) => {
    if (event.key !== "Escape") return;
    cancelDrag();
    if (menu?.type === "delete") closeMenu(true);
  }}
  onpointerdown={dismissDelete}
  onfocusin={dismissDelete}
  onblur={cancelDrag}
/>

{#if drag?.active}
  <div class="drag-label" aria-hidden="true" style:left={drag.x + 12 + "px"} style:top={drag.y + 12 + "px"}>
    <Icon data={blockIcons[drag.item.type]} />{blockLabels[drag.item.type]}
  </div>
{/if}

<div
  class="block-list content-view"
  bind:this={list}
  onfocusin={(event) => {
    const block = event.target instanceof Element ? event.target.closest<HTMLElement>("article[data-block-id]") : null;
    if (block?.dataset.blockId) onBlockFocus(block.dataset.blockId);
  }}
>
  {#each question.items as item, index (item.id)}
    {@const confirming = menu?.type === "delete" && menu.id === item.id}
    <div class="between" class:drop-marker={dropIndex === index}></div>
    <article data-block-id={item.id} aria-label={blockLabels[item.type]} class:dragging={dragging === item.id}>
      <button
        class="icon-button handle"
        type="button"
        aria-label={`Переместить блок «${blockLabels[item.type]}»`}
        title="Перетащите блок или используйте ↑ и ↓"
        onpointerdown={(event) => startDrag(event, item)}
        onpointermove={moveDrag}
        onpointerup={finishDrag}
        onpointercancel={cancelDrag}
        onlostpointercapture={cancelDrag}
        onkeydown={(event) => {
          if (event.key !== "ArrowUp" && event.key !== "ArrowDown") return;
          event.preventDefault();
          const handle = event.currentTarget;
          question.move(
            item.id,
            Math.min(question.items.length, Math.max(0, index + (event.key === "ArrowUp" ? -1 : 2)))
          );
          void tick().then(() => handle.focus());
        }}><Icon data={DragDropVerticalIcon} size={18} /></button
      >
      <span class="block-icon" title={blockLabels[item.type]}><Icon data={blockIcons[item.type]} size={23} /></span>
      <div class="delete-actions">
        {#if confirming}
          <button
            class="icon-button confirm-delete"
            type="button"
            aria-label="Подтвердить удаление"
            data-tooltip="Подтвердить удаление"
            onclick={() => deleteBlock(item.id)}
          >
            <Icon data={CheckIcon} size={22} strokeWidth={1.5} />
          </button>
        {/if}
        <button
          class="icon-button"
          class:delete={!confirming}
          type="button"
          aria-label={confirming ? "Отменить удаление" : `Удалить блок «${blockLabels[item.type]}»`}
          data-tooltip={confirming ? "Отменить удаление" : "Удалить"}
          aria-expanded={confirming}
          onclick={(event) => openMenu({ type: "delete", id: item.id, anchor: event.currentTarget })}
        >
          {#if confirming}
            <Icon data={Cancel01Icon} size={21} strokeWidth={1.5} />
          {:else}
            <Icon data={Delete02Icon} size={18} />
          {/if}
        </button>
      </div>

      <div class="fields" class:with-tools={item.type === "text" || item.type === "code"}>
        <BlockFields
          {item}
          onChange={(updated) => question.update(updated)}
          onSelect={(current, file) => question.selectFile(current, file)}
          urlFor={(current) => question.urlFor(current)}
          rendered={(id, source) => question.getRendered(id, source)}
        />
      </div>
      <button
        class="icon-button duplicate"
        type="button"
        aria-label="Дублировать"
        data-tooltip="Дублировать"
        onclick={() => question.duplicate(item.id)}
      >
        <svg
          xmlns="http://www.w3.org/2000/svg"
          viewBox="0 0 24 24"
          width="18"
          height="18"
          aria-hidden="true"
          color="currentColor"
          fill="none"
          stroke="currentColor"
          stroke-width="2"
          stroke-linecap="round"
          stroke-linejoin="round"
        >
          <path
            d="M7.5 14.5C7.5 11.2002 7.5 9.55025 8.52513 8.52513C9.55025 7.5 11.2002 7.5 14.5 7.5C17.7998 7.5 19.4497 7.5 20.4749 8.52513C21.5 9.55025 21.5 11.2002 21.5 14.5C21.5 17.7998 21.5 19.4497 20.4749 20.4749C19.4497 21.5 17.7998 21.5 14.5 21.5C11.2002 21.5 9.55025 21.5 8.52513 20.4749C7.5 19.4497 7.5 17.7998 7.5 14.5Z"
          />
          <path
            d="M7.5 16.5C6.10355 16.5 5.40533 16.5 4.84402 16.3036C3.83866 15.9518 3.0482 15.1613 2.69641 14.156C2.5 13.5947 2.5 12.8964 2.5 11.5V9.5C2.5 6.20017 2.5 4.55025 3.52513 3.52513C4.55025 2.5 6.20017 2.5 9.5 2.5H11.5C12.8964 2.5 13.5947 2.5 14.156 2.69641C15.1613 3.0482 15.9518 3.83866 16.3036 4.84402C16.5 5.40533 16.5 6.10355 16.5 7.5"
          />
        </svg>
      </button>
    </article>
  {/each}
  <div class="end" class:expanded={addMenuOpen} class:drop-marker={dropIndex === question.items.length}>
    <div class="add-block-area" class:expanded={addMenuOpen} style:--last-option={radialOptions.length - 1}>
      <button
        class="add-block-trigger"
        type="button"
        bind:this={addButton}
        aria-label={addMenuOpen ? "Закрыть меню" : question.items.length ? "Добавить блок" : "Добавить первый блок"}
        aria-haspopup="menu"
        aria-expanded={addMenuOpen}
        onkeydown={(event) => {
          if (event.key === "Escape" && addMenuOpen) closeMenu(true);
        }}
        onclick={(event) => openMenu({ type: "insert", anchor: event.currentTarget })}
      >
        <span class="radial-close"><Icon data={Cancel01Icon} size={24} strokeWidth={1.5} /></span>
        <span class="add-label"
          ><Icon data={Add01Icon} /><strong>{question.items.length ? "Добавить блок" : "Добавить первый блок"}</strong
          ></span
        >
      </button>
      {#if addButton}
        <EditorMenu anchor={addButton} label="Тип блока" onClose={closeMenu} width={428} radial open={addMenuOpen}>
          <div class="radial-layout">
            {#each radialOptions as { type, column, row }, index (type)}
              <button
                class="radial-option"
                class:lower={row === 3}
                type="button"
                role="menuitem"
                aria-label={blockLabels[type]}
                title={blockLabels[type]}
                style:--radial-column={column}
                style:--radial-row={row}
                style:--radial-order={index}
                style:--reverse-order={radialOptions.length - 1 - index}
                onclick={() => {
                  closeMenu(false);
                  question.insert(question.items.length, type);
                }}
              >
                <Icon data={blockIcons[type]} size={20} strokeWidth={1.8} />
                {blockLabels[type]}
              </button>
            {/each}
          </div>
        </EditorMenu>
      {/if}
    </div>
  </div>
</div>

<style>
  .block-list {
    max-width: var(--editor-content-width);
    margin: 0 auto;
  }
  article {
    position: relative;
    display: grid;
    grid-template-columns: 1.5rem 2.5rem minmax(0, 1fr) auto;
    grid-template-rows: 2.875rem;
    grid-template-areas: "handle kind tools delete";
    align-items: center;
    min-width: 0;
    padding: 0 0.75rem 0.625rem;
    border: 0.0625rem solid var(--border);
    border-radius: var(--radius);
    background: var(--surface);
  }
  @container (max-width: 17.5rem) {
    article {
      padding-inline: 0.5rem;
    }
  }
  .drag-label {
    position: fixed;
    z-index: 5;
    display: flex;
    align-items: center;
    gap: 0.375rem;
    padding: 0.375rem 0.625rem;
    background: var(--surface);
    border: 0.0625rem solid var(--primary-border);
    border-radius: var(--radius);
    color: var(--primary);
    font-size: 0.8125rem;
    font-weight: 700;
    box-shadow: 0 0.125rem 0.375rem rgb(53 92 168 / 12%);
    pointer-events: none;
  }
  .dragging {
    opacity: 0.47;
  }
  .fields {
    grid-column: 1 / -1;
    min-width: 0;
  }
  .with-tools {
    display: contents;
  }
  .block-icon {
    grid-area: kind;
    display: grid;
    place-items: center;
    width: 2rem;
    height: 2rem;
    border-radius: var(--radius-small);
    background: var(--primary-tint);
    color: var(--primary);
  }
  .handle {
    grid-area: handle;
    margin-left: -0.375rem;
    cursor: grab;
    touch-action: none;
    user-select: none;
  }
  .handle:active {
    cursor: grabbing;
  }
  .delete-actions {
    grid-area: delete;
    display: flex;
    gap: 0.25rem;
  }
  .delete,
  .confirm-delete {
    color: var(--danger);
  }
  .delete:hover,
  .confirm-delete:hover,
  .confirm-delete:focus-visible {
    background: #fff0f2;
    color: var(--danger);
  }
  .delete-actions,
  .radial-close {
    stroke-linecap: round;
    stroke-linejoin: round;
  }
  .duplicate::after,
  .delete-actions button::after {
    left: auto;
    right: 0;
    transform: none;
  }
  .duplicate::after {
    top: auto;
    bottom: 100%;
  }
  .duplicate {
    position: absolute;
    z-index: 1;
    right: 2.125rem;
    bottom: 0.1875rem;
    width: 1.625rem;
    height: 1.625rem;
    background: var(--surface);
    border: 0.0625rem solid var(--border);
    pointer-events: none;
    opacity: 0;
    --tooltip-delay: 1s;
  }
  article:hover .duplicate,
  article:focus-within .duplicate {
    pointer-events: auto;
    opacity: 1;
  }
  .between,
  .end {
    position: relative;
  }
  .between {
    height: 0.9375rem;
  }
  .drop-marker::after {
    position: absolute;
    inset: 50% 0 auto;
    height: 0.1875rem;
    border-radius: 0.125rem;
    background: var(--primary);
    content: "";
    pointer-events: none;
  }
  .end.drop-marker::after {
    top: 0.4375rem;
  }
  .end {
    padding-top: 4.0625rem;
    padding-bottom: 3.75rem;
  }
  article ~ .end:not(.expanded) {
    padding-block: 1.25rem 0.25rem;
  }
  .add-block-area {
    --stagger: 13ms;
    --duration: 150ms;
    --closed-delay: calc(var(--last-option) * var(--stagger) + var(--duration));
    height: 2.5rem;
    position: relative;
    container-type: inline-size;
  }
  .add-block-trigger {
    position: absolute;
    z-index: 1;
    left: 50%;
    top: 50%;
    translate: -50% -50%;
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    grid-template-rows: 2.5rem;
    place-items: center;
    width: min(100%, 11.25rem);
    height: 2.5rem;
    padding: 0;
    border: 0;
    background: transparent;
    color: var(--surface);
    font-size: 0.875rem;
  }
  .add-label,
  .radial-close {
    grid-area: 1 / 1;
  }
  .add-label {
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 0.375rem;
    width: 100%;
    height: 100%;
    border-radius: var(--radius);
    background: var(--primary);
    white-space: nowrap;
  }
  .add-block-trigger:hover .add-label {
    background: color-mix(in srgb, var(--primary) 88%, black);
  }
  .expanded .add-block-trigger {
    width: 2.5rem;
    border-radius: 50%;
  }
  .expanded .add-label {
    opacity: 0;
    pointer-events: none;
    transition: none;
  }
  .radial-layout {
    --step: 2.5rem;
    --center-gap: clamp(2.5rem, 16.4cqw, 4.375rem);
    --button-width: calc((100cqw - var(--center-gap)) / 2);
    position: relative;
    height: 2.5rem;
  }
  .radial-option {
    position: absolute;
    left: 50%;
    top: 50%;
    translate: -50% -50%;
    box-shadow: 0 0.125rem 0.375rem rgb(53 92 168 / 10%);
    --x: calc(var(--radial-column) * (var(--button-width) + var(--center-gap)) / 2);
    --y: calc((var(--radial-row) - 1.5) * var(--step));
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 0.375rem;
    width: var(--button-width);
    height: calc(var(--step) - 0.375rem);
    padding: 0 0.25rem;
    border: 0.0625rem solid var(--primary-border);
    border-radius: var(--radius);
    background: var(--surface);
    color: var(--primary);
    font-size: 0.8125rem;
    font-weight: 700;
    white-space: nowrap;
    opacity: 0;
    transform: scale(0.78);
  }
  .expanded .radial-option {
    pointer-events: auto;
    opacity: 1;
    translate: calc(-50% + var(--x)) calc(-50% + var(--y));
    transform: scale(1);
  }
  .radial-option:first-child {
    width: min(8.875rem, var(--button-width));
  }
  .radial-option.lower {
    --x: calc(var(--radial-column) * (var(--button-width) + 0.625rem) / 2);
  }
  .radial-option:hover,
  .radial-option:focus-visible {
    border-color: var(--primary);
    background: var(--primary-tint);
  }
  .expanded .radial-close {
    opacity: 1;
  }
  .radial-close {
    opacity: 0;
    display: grid;
    place-items: center;
    width: clamp(1.75rem, 9cqw, 2.375rem);
    height: auto;
    aspect-ratio: 1;
    border-radius: 50%;
    background: var(--primary);
    color: var(--surface);
  }
  .add-block-trigger:hover .radial-close {
    background: color-mix(in srgb, var(--primary) 88%, black);
  }
  @container (max-width: 22.8125rem) {
    .radial-option {
      font-size: 0.75rem;
      gap: 0.25rem;
    }
    .radial-option :global(svg) {
      width: 1.0625rem;
      height: 1.0625rem;
    }
  }
  @container (max-width: 20.25rem) {
    .radial-option {
      gap: 0.1875rem;
      padding: 0 0.125rem;
      font-size: 0.6875rem;
    }
    .radial-option :global(svg) {
      width: 1rem;
      height: 1rem;
    }
  }
  @container (max-width: 15.5rem) {
    .radial-option {
      font-size: 0.625rem;
    }
    .radial-option :global(svg) {
      width: 0.875rem;
      height: 0.875rem;
    }
  }

  @media (prefers-reduced-motion: no-preference) {
    .end {
      transition: padding-block var(--motion-move);
    }
    .add-label {
      transition: opacity var(--motion-enter) var(--closed-delay);
    }
    .radial-close {
      transition: opacity var(--motion-exit);
    }
    .expanded .radial-close {
      transition: opacity var(--motion-enter);
    }
    .radial-option:hover {
      scale: 1.02;
    }
    .radial-option:active {
      scale: 0.98;
    }
    .radial-option {
      --delay: calc(var(--stagger) * var(--reverse-order));
      transition:
        translate var(--motion-move) var(--delay),
        transform var(--motion-move) var(--delay),
        opacity var(--motion-exit) var(--delay),
        scale var(--motion-press);
    }
    .expanded .radial-option {
      --delay: calc(var(--stagger) * var(--radial-order));
      transition:
        translate var(--motion-move) var(--delay),
        transform var(--motion-move) var(--delay),
        opacity var(--motion-enter) var(--delay),
        scale var(--motion-press);
    }
  }
</style>
