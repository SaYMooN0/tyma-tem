import type { Identity } from "./backend/identity";
import { ApiTestsStorageService as storage } from "./backend/tests-storage";
import { ApiTestTakingService as taking } from "./backend/test-taking";
import { ApiTestsCreationService as drafts } from "./backend/tests-creation";
import type { TestContent } from "./backend/questions";

const titles = { tests: "Мои тесты", catalog: "Каталог", archive: "Архив" };
type Section = keyof typeof titles;
export type TestListData = ReturnType<typeof testList>;

export function testList(f: typeof fetch, account: Identity, section: Section) {
  const controller = new AbortController();
  const signal = AbortSignal.any([controller.signal, AbortSignal.timeout(15000)]);
  const result = Promise.all([
    storage.list(f, account.token, section === "archive", signal),
    taking.activity(f, account.token, undefined, signal)
  ]);
  return { account, section, title: titles[section], controller, result };
}

export async function copyTest(token: string, content: TestContent) {
  const name = (content.name || "Тест").slice(0, 192).trimEnd() + " · копия";
  const created = await drafts.create(fetch, token, name);
  if (!created.isOk) return created;
  const blank = await drafts.read(fetch, token, created.draftTestId);
  if (!blank.isOk) return blank;
  return drafts.save(fetch, token, created.draftTestId, blank.revision, {
    ...content,
    name,
    questions: content.questions.map((question) => ({ ...question, bankSource: undefined }))
  });
}
