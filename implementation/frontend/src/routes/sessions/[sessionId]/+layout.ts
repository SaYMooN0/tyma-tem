import type { LayoutLoad } from "./$types";
import { ApiSessionsService } from "$lib/ts/backend/sessions";
import { requireAccount, loaded } from "$lib/ts/access";
export const load: LayoutLoad = async ({ parent, params, fetch, url }) => {
  // При переходе между вкладками права редактирования могли измениться.
  void url.pathname;
  const account = requireAccount((await parent()).account);
  return { account, session: loaded(await ApiSessionsService.read(fetch, account.token, params.sessionId)) };
};
