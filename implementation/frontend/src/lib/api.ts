export function messageOf(error: unknown) {
  return error instanceof Error ? error.message : "Не удалось выполнить запрос.";
}
export const localTime = (date: string | null | undefined) =>
  date ? new Intl.DateTimeFormat("ru", { dateStyle: "short", timeStyle: "medium" }).format(new Date(date)) : "—";

export function userLabel(user: { lastName: string; firstName: string; middleName: string }): string {
  return [user.lastName, user.firstName, user.middleName].join(" ");
}
