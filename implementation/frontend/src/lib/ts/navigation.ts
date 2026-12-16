import { goto } from "$app/navigation";
import { page } from "$app/state";
export function changeQuery(name: string, value: string | null, replace = true) {
  const url = new URL(page.url.href);
  if (value) url.searchParams.set(name, value);
  else url.searchParams.delete(name);
  return goto(url, { replace, reset: false });
}
export function backTo(list: string, ...alternatives: string[]) {
  const from = page.url.searchParams.get("from");
  return from && [list, ...alternatives].includes(from.split("?")[0]) ? from : list;
}
export function objectLink(path: string) {
  const source = page.shallow?.url ?? page.url;
  const url = new URL(path, source.href);
  url.searchParams.set("from", source.pathname + source.search);
  return url.pathname + url.search;
}

export async function logout() {
  const identity = sessionStorage.getItem("tthack.identity");
  sessionStorage.removeItem("tthack.identity");
  try {
    await goto("/login", { refreshAll: true, replace: true });
  } finally {
    // A page with unsaved edits can cancel the navigation.
    if (page.data.account && identity) sessionStorage.setItem("tthack.identity", identity);
  }
}
