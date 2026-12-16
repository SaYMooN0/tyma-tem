import type { GroupSummary, User } from "$lib/ts/backend/identity";

export const maxGroups = 500;
export const maxStudents = 15000;

export function participantSelection(
  groupIds: string[],
  individualIds: string[],
  groups: ReadonlyMap<string, GroupSummary>,
  students: ReadonlyMap<string, User>
) {
  const selectedGroups = new Set(groupIds);
  const individuals = new Set<string>();
  let total = 0;
  let missing = false;

  // Each student belongs to a single group. Count whole groups without downloading their rosters.
  for (const id of selectedGroups) {
    const group = groups.get(id);
    if (group) total += group.studentCount;
    else missing = true;
  }
  for (const id of individualIds) {
    const student = students.get(id);
    if (!student || student.role !== "Student") missing = true;
    if (!student?.groupId || !selectedGroups.has(student.groupId)) individuals.add(id);
  }

  return { selectedGroups, individuals, total: missing ? 0 : total + individuals.size, missing };
}

export function filterStudents(ids: string[], students: ReadonlyMap<string, User>, query: string) {
  const terms = query.toLowerCase().trim().split(/\s+/);
  if (!terms[0]) return ids;
  return ids.filter((id) => {
    const user = students.get(id);
    const text = user ? [user.lastName, user.firstName, user.middleName, user.groupId].join(" ").toLowerCase() : id;
    return terms.every((term) => text.includes(term));
  });
}
