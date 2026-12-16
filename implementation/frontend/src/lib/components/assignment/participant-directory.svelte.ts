import { loadStudents } from "$lib/student-directory.svelte";
import { SvelteMap } from "svelte/reactivity";
import { failureText, type BackendResult, type Failure } from "$lib/ts/backend-result";
import { ApiIdentityService as identity, type GroupSummary, type User } from "$lib/ts/backend/identity";

export type Search<T> = (
  query: string,
  page: number,
  pageSize: number,
  signal: AbortSignal
) => Promise<BackendResult<Failure, { items: T[]; total: number }>>;

type Page<T> =
  | { stateName: "loading" }
  | { stateName: "empty" }
  | { stateName: "loaded"; items: T[]; total: number }
  | { stateName: "error"; message: string };

export class ParticipantDirectory<T> {
  state = $state.raw<Page<T>>({ stateName: "loading" });
  query = $state("");
  page = $state(1);
  #limit: number;
  #search: Search<T>;
  #timer?: number;
  #controller?: AbortController;

  constructor(search: Search<T>, limit: number) {
    this.#search = search;
    this.#limit = limit;
  }

  stop() {
    this.#controller?.abort();
    clearTimeout(this.#timer);
  }
  filter(query: string) {
    this.stop();
    this.query = query;
    this.state = { stateName: "loading" };
    this.#timer = window.setTimeout(() => this.load(1), query.trim() ? 200 : 0);
  }
  async load(page: number) {
    this.stop();
    this.#controller = new AbortController();
    const { signal } = this.#controller;
    this.page = page;
    this.state = { stateName: "loading" };
    const result = await this.#search(this.query.trim(), page, this.#limit, signal);
    if (signal.aborted) return;
    if (!result.isOk) this.state = { stateName: "error", message: failureText(result) };
    else
      this.state = result.items.length
        ? { stateName: "loaded", items: result.items, total: result.total }
        : { stateName: "empty" };
  }
}

export class ParticipantMetadata {
  readonly groups = new SvelteMap<string, GroupSummary>();
  readonly students = new SvelteMap<string, User>();
  state = $state.raw<{ stateName: "loading" | "ready" } | { stateName: "error"; message: string }>({
    stateName: "loading"
  });
  #controller?: AbortController;

  stop() {
    this.#controller?.abort();
  }

  async load(token: string, groupIds: string[], studentIds: string[]) {
    this.stop();
    this.#controller = new AbortController();
    const { signal } = this.#controller;
    this.state = { stateName: "loading" };
    if (groupIds.length) {
      const result = await identity.groupsByIds(fetch, token, groupIds, signal);
      if (signal.aborted) return;
      if (!result.isOk) {
        this.state = { stateName: "error", message: failureText(result) };
        return;
      }
      for (const group of result.items) this.groups.set(group.groupId, group);
    }
    const message = await loadStudents(studentIds, token, this.students, signal);
    if (signal.aborted) return;
    if (message) {
      this.state = { stateName: "error", message };
      return;
    }
    this.state = { stateName: "ready" };
  }
}
