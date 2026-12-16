import type { Identity } from "./backend/identity";
export function readIdentity(): Identity | undefined {
  try {
    const value: unknown = JSON.parse(sessionStorage.getItem("tthack.identity") ?? "null");
    if (
      !value ||
      typeof value !== "object" ||
      !("token" in value) ||
      typeof value.token !== "string" ||
      !("user" in value)
    )
      return;
    const user = value.user;
    if (!user || typeof user !== "object" || !("role" in user) || !(user.role === "Student" || user.role === "Teacher"))
      return;
    for (const key of ["userId", "lastName", "firstName", "middleName"])
      if (typeof Reflect.get(user, key) !== "string") return;
    const payload: unknown = JSON.parse(atob(value.token.split(".")[1].replaceAll("-", "+").replaceAll("_", "/")));
    if (
      !payload ||
      typeof payload !== "object" ||
      !("exp" in payload) ||
      typeof payload.exp !== "number" ||
      payload.exp * 1000 <= Date.now()
    )
      return;
    return { token: value.token, user: user as Identity["user"] };
  } catch {
    return;
  }
}
export const home = (account: Identity) => (account.user.role === "Teacher" ? "/sessions" : "/assignments");
export function canOpen(role: Identity["user"]["role"], path: string): boolean {
  const studentPage = path === "/assignments" || path === "/history";
  if (role === "Teacher") return !studentPage;
  return studentPage || /^\/sessions\/[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(path);
}
export function nextPath(url: URL, account: Identity) {
  const path = url.searchParams.get("next");
  if (
    path?.startsWith("/") &&
    !path.startsWith("//") &&
    !path.includes("\\") &&
    new URL(path, url).origin === url.origin
  )
    return path;
  if (!url.searchParams.has("code")) return home(account);
  const invitation = new URLSearchParams(url.search);
  invitation.delete("register");
  return home(account) + "?" + invitation;
}
