import type { PageLoad } from "./$types";
import { loaded, requireAccount } from "$lib/ts/access";
import { publicationMetrics, submissionMetrics } from "$lib/ts/backend/metrics";

export const load: PageLoad = async ({ parent, fetch, depends }) => {
  const account = requireAccount((await parent()).account);
  depends("metrics:data");
  const [tests, sessions] = await Promise.all([
    publicationMetrics.list(fetch, account.token),
    submissionMetrics.list(fetch, account.token)
  ]);
  const publications = loaded(tests).items;
  const submissions = loaded(sessions).items;
  // A client clock behind the server must not exclude a just-created assignment.
  let asOf = Date.now();
  for (const test of publications) {
    asOf = Math.max(asOf, Date.parse(test.publishedAt), Date.parse(test.assignedAt ?? test.publishedAt));
  }
  for (const session of submissions) asOf = Math.max(asOf, Date.parse(session.closedAt));
  return { account, tests: publications, sessions: submissions, asOf };
};
