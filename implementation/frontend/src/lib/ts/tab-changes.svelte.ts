/** One editing session per tab. Callers decide which values form a single change. */
export class TabChanges<T extends object, K extends keyof T> {
  saved: T;
  value: T;
  saving = $state(false);
  error = $state("");
  // The write may have reached the server even when the response was lost.
  unconfirmed = $state(false);
  readonly keys = $derived.by(() => this.compare(this.saved, this.value));
  readonly dirty = $derived(this.unconfirmed || this.keys.length > 0);
  private readonly compare: (saved: T, value: T) => K[];

  constructor(initial: T, compare: (saved: T, value: T) => K[]) {
    this.compare = compare;
    this.saved = $state.raw(initial);
    this.value = $state(structuredClone(initial));
  }

  reset(key?: K) {
    if (this.saving) return;
    if (key === undefined) this.value = structuredClone(this.saved);
    else this.value[key] = structuredClone(this.saved[key]);
    this.error = "";
  }

  async save(write: (value: T) => Promise<{ saved: T; value?: T } | null>) {
    if (this.saving) return false;
    if (!this.dirty) return true;
    this.saving = true;
    this.error = "";
    try {
      const result = await write(this.value);
      if (!result) return false;
      const { saved, value } = result;
      this.unconfirmed = false;
      this.saved = saved;
      this.value = value ?? structuredClone(saved);
      return true;
    } catch (reason) {
      this.error = reason instanceof Error ? reason.message : "Не удалось сохранить изменения. Повторите попытку.";
      return false;
    } finally {
      this.saving = false;
    }
  }
}
