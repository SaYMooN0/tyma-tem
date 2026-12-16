import type { ContentItem } from "./types";

const readingInset = 12;

export interface ViewPosition {
  id: string;
  fraction: number;
  atTop?: boolean;
}

function blocks(pane: HTMLElement) {
  return [...pane.querySelectorAll<HTMLElement>("[data-block-id]")];
}

function offset(pane: HTMLElement, block: HTMLElement) {
  return block.getBoundingClientRect().top - pane.getBoundingClientRect().top - pane.clientTop;
}

export class ViewNavigation {
  #automatic = new WeakMap<HTMLElement, number>();

  read(pane: HTMLElement): ViewPosition | undefined {
    if (!pane.clientHeight) return;
    const items = blocks(pane);
    const block = items.find((item) => offset(pane, item) + item.offsetHeight > readingInset) ?? items.at(-1);
    if (!block?.dataset.blockId) return;
    const fraction = (readingInset - offset(pane, block)) / Math.max(1, block.offsetHeight);
    return {
      id: block.dataset.blockId,
      atTop: pane.scrollTop === 0,
      fraction: Math.min(1, Math.max(0, fraction))
    };
  }

  fromScroll(pane: HTMLElement) {
    if (!this.#isAutomatic(pane)) return this.read(pane);
  }

  syncCodeScroll(source: HTMLElement, pane: HTMLElement) {
    if (this.#isAutomatic(source)) return;
    this.#alignCode(source, pane);
  }

  alignCodeScrolls(source: HTMLElement, pane: HTMLElement) {
    if (!source.clientHeight || !pane.clientHeight) return;
    for (const scroller of source.querySelectorAll<HTMLElement>(".cm-scroller")) {
      this.#alignCode(scroller, pane);
    }
  }

  align(pane: HTMLElement, position: ViewPosition, items: ContentItem[]) {
    if (!pane.clientHeight) return;
    if (position.atTop) return this.#scroll(pane, -pane.scrollTop);
    const available = blocks(pane);
    let block = available.find((node) => node.dataset.blockId === position.id);
    let fraction = position.fraction;
    if (!block) {
      const index = items.findIndex((item) => item.id === position.id);
      const byId = new Map(available.map((node) => [node.dataset.blockId, node]));
      for (let distance = 1; distance < items.length && !block; distance++) {
        const after = byId.get(items[index + distance]?.id);
        block = after ?? byId.get(items[index - distance]?.id);
        fraction = after ? 0 : 1;
      }
    }
    if (block) this.#scroll(pane, offset(pane, block) + fraction * block.offsetHeight - readingInset);
  }

  focus(pane: HTMLElement, id: string) {
    const block = blocks(pane).find((node) => node.dataset.blockId === id);
    const field = block?.querySelector<HTMLElement>(".tiptap, textarea, .cm-content, .file-field button");
    if (!block || !field || !pane.clientHeight) return;
    field.focus({ preventScroll: true });
    const top = offset(pane, block);
    const fieldTop = offset(pane, field);
    const fieldHeight = Math.min(field.offsetHeight, 48);
    const initial = top - readingInset;
    const visible = fieldTop + fieldHeight - pane.clientHeight + readingInset;
    this.#scroll(pane, Math.max(initial, visible));
  }

  #alignCode(source: HTMLElement, pane: HTMLElement) {
    if (!pane.clientHeight) return;
    const id = source.closest<HTMLElement>("[data-block-id]")?.dataset.blockId;
    if (!id) return;
    const target = pane.querySelector<HTMLElement>(`[data-block-id="${CSS.escape(id)}"] .cm-scroller`);
    if (target) this.#scroll(target, source.scrollTop - target.scrollTop);
  }

  #isAutomatic(element: HTMLElement) {
    const position = this.#automatic.get(element);
    if (position !== undefined && Math.abs(position - element.scrollTop) < 1) return true;
    this.#automatic.delete(element);
    return false;
  }

  #scroll(pane: HTMLElement, distance: number) {
    const previous = pane.scrollTop;
    pane.scrollTop = previous + distance;
    if (pane.scrollTop !== previous) this.#automatic.set(pane, pane.scrollTop);
  }
}
