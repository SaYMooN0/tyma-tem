import { SvelteMap } from "svelte/reactivity";
import type { User } from "$lib/ts/backend/identity";
import { loadStudents } from "$lib/student-directory.svelte";

export class RosterDirectory {
  readonly users = new SvelteMap<string, User>();
  loading = $state(false);
  error = $state("");
  async load(ids: string[], token: string, signal: AbortSignal) {
    this.error = "";
    this.loading = ids.some((id) => !this.users.has(id));
    const message = await loadStudents(ids, token, this.users, signal);
    if (!signal.aborted) {
      this.error = message;
      this.loading = false;
    }
  }
}

import { untrack } from "svelte";
import { userLabel } from "$lib/api";

export function rosterNames(ids: () => string[], token: () => string) {
  const directory = new RosterDirectory();
  const key = $derived([...new Set(ids())].sort().join(","));
  let retry = $state(0);
  $effect(() => {
    const list = key ? key.split(",") : [];
    const account = token();
    const controller = new AbortController();
    void retry;
    untrack(() => void directory.load(list, account, controller.signal));
    return () => controller.abort();
  });
  return {
    directory,
    retry: () => retry++,
    name: (id: string) => {
      const user = directory.users.get(id);
      return user ? userLabel(user) : directory.loading ? "Загрузка…" : "Студент недоступен";
    }
  };
}
