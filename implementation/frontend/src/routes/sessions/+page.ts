import { ApiTestTakingService } from "$lib/ts/backend/test-taking";
import { scheduleItems } from "$lib/ts/schedule";
import type { PageLoad } from "./$types";
import { ApiSessionsService } from "$lib/ts/backend/sessions";
import { requireAccount, loaded } from "$lib/ts/access";
export const load: PageLoad = async ({ parent, fetch, url }) => {
  const account = requireAccount((await parent()).account);
  const testId = url.searchParams.get("testId");
  const results = testId && url.searchParams.get("view") === "results";
  const [list, activity] = await Promise.all([
    ApiSessionsService.list(fetch, account.token, testId),
    results ? ApiTestTakingService.activity(fetch, account.token, testId) : null
  ]);
  const items = loaded(list).items;
  return {
    account,
    items: results ? items : await scheduleItems(fetch, account.token, items),
    activity: activity ? loaded(activity).items : []
  };
};
