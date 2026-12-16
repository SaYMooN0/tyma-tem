import type { PageLoad } from "./$types";
import { testList } from "$lib/ts/test-list";
import { requireAccount } from "$lib/ts/access";

export const load: PageLoad = async ({ parent, fetch }) => {
  return testList(fetch, requireAccount((await parent()).account), "catalog");
};
