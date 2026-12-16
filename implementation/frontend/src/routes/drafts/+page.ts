import type { PageLoad } from "./$types";
import { requireAccount } from "$lib/ts/access";
import { requestDrafts } from "./_ts_drafts/drafts.svelte";

export const load: PageLoad = async ({ parent, fetch, depends }) => {
  const account = requireAccount((await parent()).account);
  depends("drafts:list");
  return { account, request: requestDrafts(fetch, account.token) };
};
