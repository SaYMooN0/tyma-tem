import { SvelteMap } from "svelte/reactivity";
import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
import { ApiTestTakingService as taking } from "$lib/ts/backend/test-taking";
import { failureText } from "$lib/ts/backend-result";
import { maxAttachmentBytes, type Body } from "$lib/ts/backend/questions";
import { normalizeHtml } from "./tools";
import { hasContent, newBlock } from "./types";
import type { BlockType, ContentItem, RenderedSource } from "./types";

export class QuestionState {
  #files = new SvelteMap<string, string>();
  #requests = new Map<string, AbortController>();
  #token: string;
  #attemptId?: string;
  #onChange?: (items: ContentItem[]) => void;
  pending = $state(0);
  error = $state("");
  constructor(body: Body, token: string, attemptId?: string, onChange?: (items: ContentItem[]) => void) {
    this.#token = token;
    this.#attemptId = attemptId;
    this.#onChange = onChange;
    if (body.contentItems?.length) {
      this.items = body.contentItems.map((item) =>
        item.type === "text" ? { ...item, data: { html: normalizeHtml(item.data.html) } } : structuredClone(item)
      );
    } else {
      const para = document.createElement("p");
      para.textContent = body.content ?? "";
      this.items = [{ id: crypto.randomUUID(), type: "text", data: { html: para.textContent ? para.outerHTML : "" } }];
    }
    this.loadFiles();
  }
  loadFiles() {
    this.error = "";
    for (const item of this.items) {
      if (!("file" in item.data) || !item.data.file) continue;
      const key = item.data.file.objectKey;
      if (this.#files.has(key) || this.#requests.has(key)) continue;
      const controller = new AbortController();
      this.#requests.set(key, controller);
      const read = this.#attemptId
        ? taking.download(fetch, this.#token, this.#attemptId, key, controller.signal)
        : drafts.download(fetch, this.#token, key, controller.signal);
      void read
        .then((blob) => {
          if (controller.signal.aborted) return;
          if (blob) this.#files.set(key, URL.createObjectURL(blob));
          else this.error = "Вложение недоступно.";
        })
        .catch(() => {
          if (!controller.signal.aborted) this.error = "Не удалось загрузить вложение.";
        })
        .finally(() => this.#requests.delete(key));
    }
  }
  #changed() {
    this.#onChange?.(this.items);
  }

  #rendered = new SvelteMap<string, { source: string; result: RenderedSource }>();
  items = $state.raw<ContentItem[]>([]);
  preview = $derived(this.items.filter(hasContent));
  json = $derived(JSON.stringify({ contentItems: this.items }, null, 2));
  focusTarget = $state("");

  insert(index: number, type: BlockType) {
    const item = newBlock(type);
    this.items = this.items.toSpliced(index, 0, item);
    this.#changed();
    this.focusTarget = item.id;
  }

  update(item: ContentItem) {
    const index = this.items.findIndex(({ id }) => id === item.id);
    if (index < 0) return;
    this.items = this.items.with(index, item);
    this.#changed();
  }

  duplicate(id: string) {
    const index = this.items.findIndex((item) => item.id === id);
    if (index < 0) return;
    const copy = structuredClone(this.items[index]);
    copy.id = crypto.randomUUID();
    this.items = this.items.toSpliced(index + 1, 0, copy);
    this.#changed();
    this.focusTarget = copy.id;
  }

  remove(id: string) {
    this.items = this.items.filter((item) => item.id !== id);
    this.#changed();
    this.#rendered.delete(id);
  }

  move(id: string, gap: number) {
    const from = this.items.findIndex((item) => item.id === id);
    if (from < 0 || from === gap || from + 1 === gap) return;
    const to = gap > from ? gap - 1 : gap;
    this.items = this.items.toSpliced(from, 1).toSpliced(to, 0, this.items[from]);
    this.#changed();
  }

  async selectFile(item: ContentItem<"image" | "audio" | "file">, file: File) {
    if (file.size === 0 || file.size > maxAttachmentBytes) {
      this.error = "Выберите непустой файл до 16 МБ.";
      return;
    }
    this.error = "";
    this.#requests.get(item.id)?.abort();
    const request = new AbortController();
    this.#requests.set(item.id, request);
    this.pending++;
    try {
      const result = await drafts.upload(fetch, this.#token, item.type, file, request.signal);
      if (request.signal.aborted || !this.items.some((entry) => entry.id === item.id)) return;
      if (!result.isOk) {
        this.error = failureText(result);
        return;
      }
      const { objectKey, fileName, mimeType, size } = result;
      this.#files.set(objectKey, URL.createObjectURL(file));
      this.update({ ...item, data: { file: { objectKey, fileName, mimeType, size } } });
    } finally {
      this.pending--;
      if (this.#requests.get(item.id) === request) this.#requests.delete(item.id);
    }
  }
  urlFor(item: ContentItem<"image" | "audio" | "file">) {
    return item.data.file ? this.#files.get(item.data.file.objectKey) : undefined;
  }
  setRendered(id: string, source: string, result: RenderedSource) {
    this.#rendered.set(id, { source, result });
  }

  getRendered(id: string, source: string): RenderedSource {
    const entry = this.#rendered.get(id);
    return entry?.source === source ? entry.result : { status: "pending" };
  }

  dispose() {
    for (const request of this.#requests.values()) request.abort();
    for (const url of this.#files.values()) URL.revokeObjectURL(url);
    this.#files.clear();
  }
}
