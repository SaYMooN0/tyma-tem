<script lang="ts">
  import Dialog from "../Dialog.svelte";
  import { tick } from "svelte";
  import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
  import { failureText } from "$lib/ts/backend-result";
  import { defaultContent, maxAttachmentBytes, type Question } from "$lib/ts/backend/questions";
  import { parseImport, prompt, appendImport } from "./import-json";
  import { questionKinds } from "./questions";

  let {
    token,
    available = 100,
    apply
  }: {
    token: string;
    available?: number;
    apply: (questions: Question[]) => Promise<void>;
  } = $props();
  let dialog: Dialog;
  let picker: HTMLInputElement;
  let source = $state("");
  let files = $state<File[]>([]);
  let error = $state("");
  let busy = $state(false);
  let copied = $state(false);
  let manual = $state(false);
  let fallback = $state<HTMLTextAreaElement>();
  let preview = $derived.by(() => {
    if (!source.trim()) return;
    try {
      return parseImport(source, available);
    } catch (e) {
      return (e as Error).message;
    }
  });
  export function open() {
    copied = false;
    manual = false;
    error = "";
    dialog.open();
  }
  async function copy() {
    try {
      await navigator.clipboard.writeText(prompt);
      copied = true;
      manual = false;
    } catch {
      manual = true;
      await tick();
      fallback?.select();
    }
  }
  async function load(file?: File) {
    if (!file) return;
    error = "";
    if (file.size > 2 * 1024 * 1024) {
      error = "Выберите JSON до 2 МиБ.";
      return;
    }
    try {
      source = await file.text();
    } catch {
      error = "Не удалось прочитать файл.";
    }
  }
  async function submit() {
    if (!preview || typeof preview === "string" || busy) return;
    busy = true;
    error = "";
    try {
      const { questions, attachments } = parseImport(source, available);
      for (const name of attachments.keys()) {
        const matches = files.filter((f) => f.name === name);
        if (matches.length !== 1) throw Error("Прикрепите один файл «" + name + "».");
        if (!matches[0].size || matches[0].size > maxAttachmentBytes)
          throw Error("Проверьте размер «" + name + "». Допустимо до 16 МиБ.");
      }
      for (const [name, { kind, targets }] of attachments) {
        const file = files.find((f) => f.name === name)!;
        const result = await drafts.upload(fetch, token, kind, file, new AbortController().signal);
        if (!result.isOk) throw Error(name + " — " + failureText(result));
        for (const target of targets)
          target.file = {
            objectKey: result.objectKey,
            fileName: result.fileName,
            mimeType: result.mimeType,
            size: result.size
          };
      }
      // Validate only the incoming questions, so a teacher can keep other, unfinished questions.
      const check = await drafts.preview(
        fetch,
        token,
        appendImport(defaultContent({ name: "Импорт" }), questions),
        crypto.randomUUID()
      );
      if (!check.isOk) {
        const detail = "fields" in check && check.fields ? Object.entries(check.fields)[0] : undefined;
        const index = detail?.[0].match(/questions\[(\d+)\]/)?.[1];
        throw Error(
          (index !== undefined ? "Вопрос " + (Number(index) + 1) + ". " : "") + (detail?.[1][0] ?? failureText(check))
        );
      }
      await apply(questions);
      source = "";
      files = [];
      dialog.close();
    } catch (e) {
      error = e instanceof Error ? e.message : "Не удалось импортировать. Проверьте подключение.";
    } finally {
      busy = false;
    }
  }
</script>

<Dialog bind:this={dialog} label="Импорт JSON" framed width="43rem" blocked={busy}>
  <div class="stack import">
    <div class="line intro">
      <strong>1. Подготовьте вопросы</strong>
      <button onclick={copy} disabled={busy}>{copied ? "Промпт скопирован" : "Скопировать промпт"}</button>
    </div>
    <p class="quiet">
      Вставьте промпт в новый чат с ИИ. В конце добавьте только вопрос или тему. По желанию укажите тип и количество
      вопросов.
    </p>
    {#if manual}
      <label
        >Скопируйте выделенный промпт вручную<textarea readonly rows="4" bind:this={fallback} value={prompt}
        ></textarea></label
      >
    {/if}
    <div class="line intro">
      <label for="import-source"><strong>2. Вставьте ответ из чата</strong></label>
      <button onclick={() => picker.click()} disabled={busy}>Выбрать JSON</button>
      <input
        hidden
        type="file"
        accept=".json,application/json"
        bind:this={picker}
        onchange={() => {
          void load(picker.files?.[0]);
          picker.value = "";
        }}
      />
    </div>
    <textarea
      id="import-source"
      bind:value={source}
      rows="7"
      spellcheck="false"
      disabled={busy}
      oninput={() => (error = "")}
      placeholder={'{"questions": […]}'}
    ></textarea>
    {#if typeof preview === "string"}<p class="error" role="alert">{preview}</p>
    {:else if preview}
      <div class="summary">
        <strong>Новых вопросов — {preview.questions.length}</strong>
        <ol>
          {#each preview.questions as question}
            <li>{question.content} <small> · {questionKinds[question.kind]} · {question.maxPoints} б.</small></li>
          {/each}
        </ol>
      </div>
      {#if preview.attachments.size}
        <label
          >Вложения до 16 МиБ каждое
          <input
            type="file"
            multiple
            disabled={busy}
            onchange={(e) => {
              const selected = Array.from(e.currentTarget.files ?? []);
              files = [...files.filter((f) => !selected.some((s) => s.name === f.name)), ...selected];
              e.currentTarget.value = "";
              error = "";
            }}
          />
        </label>
        {#each [...preview.attachments.keys()] as name}
          <small>{files.some((f) => f.name === name) ? "Выбран" : "Нужен файл"} · {name}</small>
        {/each}
      {/if}
    {/if}
    <p class="quiet">
      Вопросы добавятся в конец списка и структуры. Уже созданные вопросы останутся на месте. Проверьте ответы перед
      публикацией.
    </p>
    {#if error}<p class="error" role="alert">{error}</p>{/if}
  </div>
  {#snippet actions()}
    <button disabled={busy} onclick={() => dialog.close()}>Отмена</button>
    <button class="primary" disabled={busy || !preview || typeof preview === "string"} onclick={submit}
      >{busy ? "Проверяем…" : "Добавить вопросы"}</button
    >
  {/snippet}
</Dialog>

<style>
  .import {
    padding: 1.25rem 1.5rem;
    overflow-wrap: anywhere;
    gap: 0.8rem;
  }
  .intro {
    justify-content: space-between;
    flex-wrap: wrap;
  }
  textarea {
    font:
      0.9rem/1.5 ui-monospace,
      monospace;
    width: 100%;
    resize: vertical;
    min-height: 6rem;
  }
  .summary {
    border-radius: var(--radius-small);
    background: var(--primary-tint);
    padding: 0.8rem 1rem;
  }
  ol {
    padding-left: 1.2rem;
    max-height: 10rem;
    overflow: auto;
    margin: 0.45rem 0 0;
  }
  li {
    margin-block: 0.3rem;
  }
  @media (max-width: 36rem) {
    .import {
      padding: 0.875rem;
    }
    .intro button {
      width: 100%;
    }
  }
</style>
