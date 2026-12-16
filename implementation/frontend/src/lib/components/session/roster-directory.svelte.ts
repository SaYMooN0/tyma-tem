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
