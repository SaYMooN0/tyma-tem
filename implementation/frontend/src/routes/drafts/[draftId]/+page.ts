import type { PageLoad } from "./$types";
import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
import { defaultContent } from "$lib/ts/backend/questions";
import { ApiTestsStorageService as storage } from "$lib/ts/backend/tests-storage";
import { loaded, requireAccount } from "$lib/ts/access";
export const load: PageLoad = async ({ parent, fetch, params }) => {
  const account = requireAccount((await parent()).account);
  const [draft, bank] = await Promise.all([
    drafts.read(fetch, account.token, params.draftId),
    storage.bank(fetch, account.token)
  ]);
  const item = loaded(draft);
  return { account, draft: { ...item, content: defaultContent(item.content) }, bank: loaded(bank).items };
};
