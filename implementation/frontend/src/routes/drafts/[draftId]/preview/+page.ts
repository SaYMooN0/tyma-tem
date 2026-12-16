import type { PageLoad } from "./$types";
import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
import { loaded, requireAccount } from "$lib/ts/access";
import { defaultContent } from "$lib/ts/backend/questions";

export const load: PageLoad = async ({ parent, fetch, params }) => {
  const account = requireAccount((await parent()).account);
  const draft = loaded(await drafts.read(fetch, account.token, params.draftId));
  return { account, content: defaultContent(draft.content), id: params.draftId };
};
