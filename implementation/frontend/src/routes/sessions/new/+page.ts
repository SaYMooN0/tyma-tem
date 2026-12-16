import type { PageLoad } from "./$types";
import { ApiTestsStorageService } from "$lib/ts/backend/tests-storage";
import { requireAccount, loaded } from "$lib/ts/access";
export const load: PageLoad = async ({ parent, fetch, url }) => {
  const account = requireAccount((await parent()).account);
  return {
    account,
    tests: loaded(await ApiTestsStorageService.list(fetch, account.token)).items,
    initialId: url.searchParams.get("testId") ?? ""
  };
};
