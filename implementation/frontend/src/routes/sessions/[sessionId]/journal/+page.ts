import type { PageLoad } from "./$types";
import { ApiTestsStorageService } from "$lib/ts/backend/tests-storage";

// Нумерация совпадает с просмотром опубликованного теста, даже если вопросы перемешаны.
export const load: PageLoad = async ({ parent, fetch }) => {
  const { session, account } = await parent();
  if (!session.monitoringEnabled || account.user.role !== "Teacher") return { catalog: [] };
  const test = await ApiTestsStorageService.read(fetch, account.token, session.testId);
  return {
    catalog: test.isOk
      ? test.content.questions.map((q) => ({ id: q.questionId, title: q.content?.trim() || q.category || "" }))
      : []
  };
};
