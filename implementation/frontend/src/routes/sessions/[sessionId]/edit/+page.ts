import type { PageLoad } from "./$types";
import { loaded } from "$lib/ts/access";
import { ApiTestsStorageService as storage, type TestCard } from "$lib/ts/backend/tests-storage";
import { defaultContent } from "$lib/ts/backend/questions";

export const load: PageLoad = async ({ fetch, parent }) => {
  const { session, account } = await parent();
  const { content, publishedAt, archived, authorId } = loaded(await storage.read(fetch, account.token, session.testId));
  const settings = defaultContent(content).settings;
  const test: TestCard = {
    testId: session.testId,
    authorId,
    archived,
    cover: content.cover ?? null,
    bankQuestionCount: content.questions.length,
    variantQuestionCount: content.structure.length,
    publishedAt,
    name: content.name ?? session.testName ?? "",
    navigation: settings.navigation,
    questionOrder: settings.questionOrder,
    allowAnswerEditing: settings.allowAnswerEditing,
    attemptDurationSeconds: settings.attemptDurationSeconds
  };
  return { test };
};
