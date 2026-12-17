import type { BackendResult, Failure } from "./backend-result";
import { failureText } from "./backend-result";

type ListState<T> =
  | { stateName: "loading" }
  | { stateName: "empty" }
  | { stateName: "loaded"; items: T[] }
  | { stateName: "error"; message: string; previous?: T[] };

export class LiveList<T> {
  state = $state.raw<ListState<T>>({ stateName: "loading" });
  items = $derived(
    this.state.stateName === "loaded"
      ? this.state.items
      : this.state.stateName === "error"
        ? this.state.previous
        : this.state.stateName === "empty"
          ? []
          : undefined
  );
  error = $derived(this.state.stateName === "error" ? this.state.message : "");
  #controller?: AbortController;
  #timer?: number;
  #read: (signal: AbortSignal) => Promise<BackendResult<Failure, { items: T[] }>>;
  #period: number;
  constructor(read: (signal: AbortSignal) => Promise<BackendResult<Failure, { items: T[] }>>, period: number) {
    this.#read = read;
    this.#period = period;
  }
  stop() {
    this.#controller?.abort();
    clearTimeout(this.#timer);
  }
  async refresh() {
    this.stop();
    this.#controller = new AbortController();
    const { signal } = this.#controller;
    const result = await this.#read(AbortSignal.any([signal, AbortSignal.timeout(20000)]));
    if (signal.aborted) return;
    if (!result.isOk) this.state = { stateName: "error", message: failureText(result), previous: this.items };
    else this.state = result.items.length ? { stateName: "loaded", items: result.items } : { stateName: "empty" };
    this.#timer = window.setTimeout(() => void this.refresh(), this.#period);
  }
  start() {
    const resume = () => {
      if (document.hidden) this.stop();
      else void this.refresh();
    };
    document.addEventListener("visibilitychange", resume);
    window.addEventListener("online", resume);
    resume();
    return () => {
      document.removeEventListener("visibilitychange", resume);
      window.removeEventListener("online", resume);
      this.stop();
    };
  }
}
