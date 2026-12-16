export const panelLabels = { editor: "Редактор", preview: "Превью", json: "JSON" } as const;
export type Panel = keyof typeof panelLabels;
export const panelOrder: Panel[] = ["editor", "preview", "json"];
export const gutter = 12;

export class PanelLayout {
  visible = $state<Panel[]>(["editor", "preview"]);
  width = $state(0);
  #saved = $state<Record<string, number[]>>({});
  #key = $derived(this.visible.join(","));
  available = $derived(Math.max(0, this.width - gutter * (this.visible.length - 1)));
  minimum = $derived(Math.min(240, this.available / this.visible.length));
  widths = $derived.by(() => {
    const saved = this.#saved[this.#key];
    const count = this.visible.length;
    if (!saved) return this.visible.map(() => this.available / count);

    // Fix undersized columns first, then share the rest in the saved proportions.
    const result = Array<number>(count).fill(0);
    const remaining = new Set(this.visible.map((_, index) => index));
    let space = this.available;
    while (remaining.size) {
      const total = [...remaining].reduce((sum, index) => sum + saved[index], 0);
      const small = [...remaining].filter((index) => (space * saved[index]) / total < this.minimum);
      if (!small.length) {
        for (const index of remaining) result[index] = (space * saved[index]) / total;
        break;
      }
      for (const index of small) {
        result[index] = this.minimum;
        space -= this.minimum;
        remaining.delete(index);
      }
    }
    return result;
  });

  constructor() {
    try {
      const prefs: unknown = JSON.parse(localStorage.getItem("tthack.editor.panels") ?? "null");
      if (!prefs || typeof prefs !== "object") return;
      if ("visible" in prefs && Array.isArray(prefs.visible)) {
        const requested: unknown[] = prefs.visible;
        const panels = panelOrder.filter((panel) => requested.includes(panel));
        if (panels.length) this.visible = panels;
      }
      if ("sizes" in prefs && prefs.sizes && typeof prefs.sizes === "object") {
        for (const [key, sizes] of Object.entries(prefs.sizes)) {
          if (
            Array.isArray(sizes) &&
            sizes.length === key.split(",").length &&
            key.split(",").every((name) => panelOrder.some((panel) => panel === name)) &&
            sizes.every((v) => Number.isFinite(v) && v > 0 && v <= 1)
          )
            this.#saved[key] = sizes;
        }
      }
    } catch {
      /* Storage is optional. */
    }
  }

  persist() {
    try {
      localStorage.setItem("tthack.editor.panels", JSON.stringify({ visible: this.visible, sizes: this.#saved }));
    } catch {
      /* Keep in-memory sizes if storage is unavailable. */
    }
  }

  toggle(panel: Panel) {
    const active = this.visible.includes(panel);
    if (active && this.visible.length === 1) return;
    this.visible = panelOrder.filter((key) => (key === panel ? !active : this.visible.includes(key)));
    this.persist();
  }

  resize(index: number, start: number[], offset: number) {
    if (!this.available) return;
    const left = start[index];
    const right = start[index + 1];
    const movement = Math.max(this.minimum - left, Math.min(right - this.minimum, offset));
    const next = start.with(index, left + movement).with(index + 1, right - movement);
    this.#saved[this.#key] = next.map((width) => width / this.available);
    this.persist();
  }
}
