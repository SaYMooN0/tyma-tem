import { failureText } from "./ts/backend-result";
import { userLabel } from "./api";
import { ApiIdentityService as identity, type User } from "./ts/backend/identity";
import { SvelteSet } from "svelte/reactivity";
export const rosterPageSize = 25;
export function studentLabels(token: () => string) {
  const studentsById = $state<Record<string, User>>({});
  const requested = new SvelteSet<string>();

  function remember(students: User[]) {
    for (const student of students) {
      studentsById[student.userId] = student;
    }
  }

  function lookup(ids: readonly string[]) {
    for (const id of ids) {
      if (studentsById[id] || requested.has(id)) continue;
      requested.add(id);
      void identity.user(fetch, token(), id).then((result) => {
        if (result.isOk) remember([result]);
        else requested.delete(id);
      });
    }
  }

  function label(id: string, includeGroup = false) {
    const student = studentsById[id];
    return student ? userLabel(student) + (includeGroup && student.groupId ? ` · ${student.groupId}` : "") : id;
  }

  return { remember, lookup, label };
}

// Keep directory requests bounded even when thousands of students were assigned individually.
export async function loadStudents(
  ids: readonly string[],
  token: string,
  students: Map<string, User>,
  signal: AbortSignal
) {
  const missing = ids.filter((id) => !students.has(id));
  let offset = 0;
  let error = "";
  const batchSize = 500;
  async function nextBatch() {
    while (!signal.aborted && !error && offset < missing.length) {
      const batch = missing.slice(offset, offset + batchSize);
      offset += batchSize;
      const result = await identity.usersByIds(fetch, token, batch, signal);
      if (signal.aborted) return;
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      for (const user of result.items) if (user.role === "Student") students.set(user.userId, user);
    }
  }
  await Promise.all(Array.from({ length: Math.min(4, Math.ceil(missing.length / batchSize)) }, nextBatch));
  return error;
}
