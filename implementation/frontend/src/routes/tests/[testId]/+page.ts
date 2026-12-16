import type { PageLoad } from "./$types";
import { ApiTestsStorageService as storage } from "$lib/ts/backend/tests-storage";
import { loaded, requireAccount } from "$lib/ts/access";
export const load: PageLoad = async ({ parent, fetch, params }) => {
  const account = requireAccount((await parent()).account);
  const result = loaded(await storage.read(fetch, account.token, params.testId));
  return { account, id: params.testId, version: result };
};
