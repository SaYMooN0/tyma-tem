import { scheduleItems } from "$lib/ts/schedule";
import type { PageLoad } from "./$types";
import { ApiSessionsService } from "$lib/ts/backend/sessions";
import { requireAccount, loaded } from "$lib/ts/access";
export const load: PageLoad = async ({ parent, fetch }) => {
  const account = requireAccount((await parent()).account);
  return {
    account,
    items: await scheduleItems(fetch, account.token, loaded(await ApiSessionsService.list(fetch, account.token)).items)
  };
};
