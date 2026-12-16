import type { PageLoad } from "./$types";
import { testList } from "$lib/ts/test-list";
import { requireAccount } from "$lib/ts/access";
import { redirect } from "@sveltejs/kit";

export const load: PageLoad = async ({ parent, fetch, url }) => {
  const view = url.searchParams.get("view");
  if (view === "drafts" || view === "archive" || view === "published") {
    const target = new URL(url.href);
    target.pathname = view === "published" ? "/catalog" : "/" + view;
    target.searchParams.delete("view");
    redirect(307, target.pathname + target.search);
  }
  return testList(fetch, requireAccount((await parent()).account), "tests");
};
