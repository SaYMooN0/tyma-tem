import { redirect, error } from "@sveltejs/kit";
import { failureText, type BackendResult, type Failure } from "./backend-result";
import type { Identity } from "./backend/identity";
export function requireAccount(account?: Identity) {
  if (!account) redirect(307, "/login");
  return account;
}
export function loaded<T extends object>(result: BackendResult<Failure, T>) {
  if (!result.isOk) {
    if (result.errKey === "Unauthenticated") {
      sessionStorage.removeItem("tthack.identity");
      redirect(307, "/login");
    }
    error(result.errKey === "FetchErr" ? 503 : result.errKey.endsWith("NotFound") ? 404 : 403, failureText(result));
  }
  return result;
}
