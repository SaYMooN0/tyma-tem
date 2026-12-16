import type { LayoutLoad } from "./$types";
import { redirect } from "@sveltejs/kit";
import { readIdentity, home, nextPath, canOpen } from "$lib/ts/account";
export const ssr = false;
export const load: LayoutLoad = ({ url, depends }) => {
  depends("account:session");
  const account = readIdentity();
  const path = url.pathname;
  const guest = path === "/login" || path === "/" || path.startsWith("/register/");
  if (!account && !guest) {
    redirect(307, "/login?next=" + encodeURIComponent(path + url.search));
  }
  if (account && guest) {
    redirect(307, nextPath(new URL(url.href), account));
  }
  if (account && !canOpen(account.user.role, path)) {
    redirect(307, home(account));
  }
  return { account };
};
