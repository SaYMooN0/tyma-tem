import { TabChanges } from "$lib/ts/tab-changes.svelte";
import { failureText, writeUnconfirmed } from "$lib/ts/backend-result";
import { ApiTestsCreationService as drafts, type Draft } from "$lib/ts/backend/tests-creation";
import { defaultContent, type Cover, type TestContent } from "$lib/ts/backend/questions";
import {
  afterSave,
  copyMain,
  fieldMessages,
  type MainForm,
  changedFields,
  formErrors,
  fromContent,
  isFile,
  mainPayload
} from "./main-form";

export class MainEditor {
  readonly changes;
  private readonly uploads = new WeakMap<File, Cover>();
  private readonly controller = new AbortController();

  private rejection = $state.raw<{ form: MainForm; fields: Record<string, string[]> }>();
  readonly serverErrors = $derived.by(() =>
    this.rejection ? fieldMessages(this.rejection.fields, this.rejection.form, this.changes.value) : {}
  );

  constructor(content: TestContent) {
    this.changes = new TabChanges(fromContent(content), changedFields);
  }

  dispose() {
    this.controller.abort();
  }

  save(token: string, id: string, flush: () => Promise<boolean>, onSaved: (draft: Draft) => void) {
    return this.changes.save(async (current) => {
      this.rejection = undefined;
      const form = copyMain(current);
      if (Object.keys(formErrors(form)).length) return null;
      if (!(await flush())) throw new Error("Не удалось сохранить вопросы и структуру теста. Повторите попытку.");
      const signal = AbortSignal.any([this.controller.signal, AbortSignal.timeout(60000)]);
      const choice = form.cover;
      let cover = isFile(choice) ? this.uploads.get(choice) : choice;
      if (!cover && isFile(choice)) {
        const upload = await drafts.upload(fetch, token, "image", choice, signal);
        if (!upload.isOk) {
          if ("fields" in upload && upload.fields) {
            const message = Object.values(upload.fields).flat()[0];
            if (message) {
              this.rejection = { form, fields: { cover: [message] } };
              return null;
            }
          }
          throw new Error(failureText(upload));
        }
        const { objectKey, mimeType, fileName, size } = upload;
        cover = { file: { objectKey, mimeType, fileName, size } };
        this.uploads.set(choice, cover);
      }
      if (!cover) throw new Error("Выберите обложку.");
      const result = await drafts.saveMain(fetch, token, id, mainPayload(form, cover), signal);
      if (!result.isOk) {
        if (writeUnconfirmed(result)) this.changes.unconfirmed = true;
        if (result.errKey === "RouteNotFound")
          throw new Error(
            "Сервис черновиков не поддерживает сохранение настроек. Правки на странице. Повторите после обновления сервиса."
          );
        if ("fields" in result && result.fields) {
          if (Object.keys(fieldMessages(result.fields, form, form)).length) {
            this.rejection = { form, fields: result.fields };
            return null;
          }
          throw new Error(Object.values(result.fields).flat()[0] || failureText(result));
        }
        throw new Error(failureText(result));
      }
      const content = defaultContent(result.content);
      onSaved({ ...result, content });
      // Keep dormant inputs only in the working copy. A rollback must always restore the actual saved setting.
      return { saved: fromContent(content), value: afterSave(content, form, current) };
    });
  }
}
