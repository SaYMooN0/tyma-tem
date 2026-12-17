import type { PageLoad } from "./$types";
import { requireAccount } from "$lib/ts/access";
export const load: PageLoad = async ({ parent }) => ({ account: requireAccount((await parent()).account) });
