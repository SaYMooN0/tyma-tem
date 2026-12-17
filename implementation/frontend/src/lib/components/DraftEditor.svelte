<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import { untrack, tick, onDestroy, onMount } from "svelte";
  import { beforeNavigate, goto } from "$app/navigation";
  import { navigating, page } from "$app/state";
  import PageTabs from "./PageTabs.svelte";
  import Dialog from "./Dialog.svelte";
  import MainChanges from "./draft/MainChanges.svelte";
  import Publication from "./draft/Publication.svelte";
  import { logout } from "$lib/ts/navigation";
  import JsonImport from "./draft/JsonImport.svelte";
  import { appendImport } from "./draft/import-json";
  import QuestionList from "./draft/QuestionList.svelte";
  import QuestionBank from "./draft/QuestionBank.svelte";
  import { draftTabUrl, matches, questionCursor, newQuestion, questionLimit, withoutQuestion } from "./draft/questions";
  import { issuesFor, type Block, type Issue } from "./draft/publication";
  import { PublicationFlow } from "./draft/publication-flow.svelte";
  import { MainEditor } from "./draft/main-editor.svelte";
  import MainSettings from "./draft/MainSettings.svelte";
  import QuestionSettings from "./draft/QuestionSettings.svelte";
  import Structure from "./draft/Structure.svelte";
  import QuestionAnswer from "./QuestionAnswer.svelte";
  import Icon from "./Icon.svelte";
  import {
    ArrowLeft02Icon,
    ArrowRight02Icon,
    CheckmarkCircle02Icon,
    ReloadIcon,
    Add01Icon,
    BookOpen01Icon,
    Task01Icon,
    OpenPreviewIcon,
    Flowchart01Icon,
    File01Icon
  } from "$lib/icons/ui";
  import { ApiTestsCreationService as drafts, type Draft } from "$lib/ts/backend/tests-creation";
  import type { Question, TestContent } from "$lib/ts/backend/questions";
  import type { ContentItem } from "./content/types";
  import { failureText, writeUnconfirmed, type Failure } from "$lib/ts/backend-result";
  import { normalizeHtml } from "./content/tools";
  import ContentEditor from "./content/ContentEditor.svelte";
  import QuestionEditor from "./QuestionEditor.svelte";

  interface Props {
    model: Draft;
    token: string;
    assign: (testId: string) => void;
    bank: BankItem[];
  }
  let { model, token, bank, assign }: Props = $props();
  let content = $state<TestContent>(structuredClone(untrack(() => $state.snapshot(model.content))));
  const publication = untrack(() => new PublicationFlow(model));
  const publishing = $derived(publication.publishing);
  let saving = $state(false);
  let revision = $state(untrack(() => model.revision));
  let error = $state("");
  let notice = $state("");
  let fieldErrors = $state<Issue[]>([]);
  let failedSnapshot = $state<string>();
  let unconfirmed = $state.raw<{ content: TestContent; signature: string }>();
  let request: Promise<void> | undefined;
  const signature = $derived(JSON.stringify(content));
  $effect(() => {
    if (!dirty || saving || pending || publishing || signature === failedSnapshot) return;
    const id = setTimeout(() => void flush(), 1000);
    return () => clearTimeout(id);
  });
  async function flush() {
    while (!disposed && (request || dirty)) {
      if (pending) return false;
      request ??= Promise.resolve().then(save);
      await request;
      if (failedSnapshot) return false;
    }
    return !disposed && !pending;
  }
  async function preview() {
    if (pending || publishing) return;
    const saved = await flush();
    if (saved && !disposed && tab === "publication") await publication.check(token, $state.snapshot(content));
  }
  $effect(() => {
    if (failedSnapshot && failedSnapshot !== signature) {
      fieldErrors = [];
      error = "";
      failedSnapshot = undefined;
    }
  });
  let pendingBlocks = $state(0),
    uploads = $state(0);
  const pending = $derived(pendingBlocks + uploads);
  function upload(delta: number) {
    uploads += delta;
  }
  let disposed = false;
  onDestroy(() => {
    disposed = true;
    publication.cancel();
  });
  let bankDialog: QuestionBank;
  let jsonDialog: JsonImport;
  onMount(() => {
    if (page.url.searchParams.get("import") === "json") {
      jsonDialog.open();
      const url = new URL(page.url.href);
      url.searchParams.delete("import");
      void goto(url, { replace: true, reset: false });
    }
  });
  async function importQuestions(questions: Question[]) {
    if (!(await flush())) throw Error("Сначала сохраните текущие изменения в черновике.");
    const next = appendImport($state.snapshot(content), questions);
    const saved = await drafts.save(fetch, token, model.draftTestId, revision, next);
    if (!saved.isOk) {
      if (writeUnconfirmed(saved)) {
        const check = await drafts.read(fetch, token, model.draftTestId);
        if (
          check.isOk &&
          questions.every((q) => check.content.questions.some((old) => old.questionId === q.questionId))
        ) {
          acceptImport(check);
          return;
        }
        throw Error("Нет подтверждения записи. Проверьте черновик после восстановления связи.");
      }
      throw Error(failureText(saved));
    }
    acceptImport(saved);
  }
  function acceptImport(saved: Draft) {
    content = saved.content;
    savedContent = JSON.stringify(content);
    revision = saved.revision;
    publication.restore(saved);
    notice = "Вопросы добавлены";
    query = error = "";
    fieldErrors = [];
    failedSnapshot = undefined;
    scrollTop = 0;
  }
  let query = $state("");
  let scrollTop = $state(0);
  let selectedId = $state("");
  let questionEditor = $state<ContentEditor>();
  let removeDialog: Dialog;
  let leave: Dialog;
  let proceed: (() => void) | undefined;
  let leaving = false;
  let linked = $state(true);
  const tabs = $derived(
    [
      { key: "main", title: "Главное", icon: File01Icon, action: () => switchTab("main") },
      { key: "questions", title: "Вопросы", icon: Task01Icon, action: () => switchTab("questions") },
      { key: "structure", title: "Структура", icon: Flowchart01Icon, action: () => switchTab("structure") },
      { key: "publication", title: "Публикация", icon: OpenPreviewIcon, action: () => switchTab("publication") }
    ].map((item) => ({ ...item, disabled: !!pending || publishing || main.changes.saving }))
  );
  const requestedTab = $derived(
    page.url.searchParams.get("tab") ?? (page.url.searchParams.has("question") ? "questions" : "main")
  );
  const tab = $derived(requestedTab === "preview" ? "publication" : requestedTab);
  let body: HTMLDivElement;
  let structure = $state<Structure>();
  let positionId = $state("");
  function fix(block: Block) {
    void switchTab(
      block.tab,
      block.question === undefined ? undefined : content.questions[block.question]?.questionId
    )?.then(async () => {
      await tick();
      if (tab !== block.tab) return;
      const path = block.path ?? "";
      if (tab === "main") {
        mainSettings?.focusField(path);
      } else if (tab === "structure") {
        await structure?.focusIssue(block.position, path);
      } else if (tab === "questions") {
        if (/maxPoints|questionDurationSeconds/.test(path)) {
          const target = body.querySelector<HTMLElement>(path.endsWith("maxPoints") ? ".score input" : ".timer input");
          (target ?? body.querySelector<HTMLElement>(".timer button"))?.focus();
        } else await questionEditor?.focusIssue(path);
      }
    });
  }
  $effect(() => {
    void tab;
    body.scrollTop = 0;
  });

  function switchTab(key: string, id?: string) {
    if (pending) return;
    if (active && !id) {
      selectedId = active.questionId;
      if (!matches(active, query, current)) query = "";
    }
    const url = draftTabUrl(page.url.href, key, id);
    if (url.href === page.url.href) return;
    return goto(url, { replace: true, reset: false });
  }
  const cursor = $derived(
    tab === "questions" ? questionCursor(content.questions, page.url.searchParams.get("question")) : undefined
  );
  const current = $derived(cursor?.index ?? -1);
  const active = $derived(content.questions[current]);
  untrack(() => {
    content.cover ??= { preset: "hills" };
  });
  const main = untrack(() => new MainEditor($state.snapshot(content)));
  onDestroy(() => main.dispose());
  let mainSettings = $state<MainSettings>();
  function saveMain() {
    return main.save(token, model.draftTestId, flush, (saved) => {
      content = saved.content;
      revision = saved.revision;
      publication.restore(saved);
      savedContent = JSON.stringify(content);
      error = notice = "";
      fieldErrors = [];
      failedSnapshot = undefined;
    });
  }
  let savedContent = $state(untrack(() => JSON.stringify(content)));
  const dirty = $derived(!!unconfirmed || signature !== savedContent || pending > 0);
  beforeNavigate((nav) => {
    if (
      leaving ||
      main.changes.dirty ||
      main.changes.saving ||
      (!dirty && !saving) ||
      nav.to?.url.pathname === page.url.pathname
    )
      return;
    nav.cancel();
    if (nav.willUnload || !nav.to) return;
    const url = nav.to.url;
    if (nav.type === "popstate") proceed = () => history.go(nav.delta);
    else if (url.pathname === "/login") proceed = () => void logout();
    else proceed = () => void goto(url);
    leave.open();
  });
  async function leaveDraft(discard = false) {
    if (!discard && !(await flush())) return;
    const next = proceed;
    leave.close();
    leaving = true;
    next?.();
  }
  function select(index: number) {
    const id = content.questions[index]?.questionId;
    if (id)
      void switchTab("questions", id)?.then(() => {
        if (active?.questionId === id) body.querySelector<HTMLElement>(".back")?.focus({ preventScroll: true });
      });
  }
  function changeBlocks(question: Question, items: ContentItem[]) {
    question.contentItems = items;
    const node = document.createElement("div");
    const text = items
      .map((item) => {
        if (item.type === "text") {
          node.innerHTML = normalizeHtml(item.data.html);
          return Array.from(node.childNodes, (child) => child.textContent?.trim()).join(" ");
        }
        if ("file" in item.data) return item.data.file?.fileName ?? "";
        if ("latex" in item.data) return item.data.latex;
        if ("source" in item.data) return item.data.source;
        return item.data.code;
      })
      .join(" ")
      .trim();
    question.content = text.slice(0, 500);
  }
  function showFailure(result: Failure) {
    notice = "";
    error = failureText(result);
    fieldErrors = issuesFor(result.fields);
  }
  function failure(result: Failure, snapshot = signature) {
    failedSnapshot = snapshot;
    showFailure(result);
  }

  const managed = $derived(content.settings.navigation === "SharedAndControlled");

  function addQuestions(sources: (Question | undefined)[] = [undefined]) {
    const start = content.questions.length;
    if (pending || !sources.length || start + sources.length > questionLimit) return;
    query = "";
    for (const source of sources) {
      const question = newQuestion(source && $state.snapshot(source));
      content.questions.push(question);
      if (content.structure.length < questionLimit)
        content.structure.push({ slotId: crypto.randomUUID(), kind: "Fixed", questionIds: [question.questionId] });
    }
    void switchTab("questions", content.questions[start].questionId)?.then(async () => {
      await tick();
      if (!sources[0] && current === start && tab === "questions") await questionEditor?.focusIssue("content");
    });
  }

  function deleteQuestion() {
    if (pending || !active) return;
    const index = current;
    const id = active.questionId;
    removeDialog.close();
    selectedId = cursor?.next ?? cursor?.previous ?? "";
    query = "";
    content.questions.splice(index, 1);
    content.structure = withoutQuestion(content.structure, id);
    void switchTab("questions");
  }

  // Only retry the previous payload against the old revision. The server accepts that
  // revision if the payload already matches, and refuses to overwrite a different edit.
  async function reconcile(previous: { content: TestContent; signature: string }, captured: string) {
    const currentDraft = await drafts.read(fetch, token, model.draftTestId);
    if (!currentDraft.isOk) {
      failure(currentDraft, captured);
      return;
    }
    if (currentDraft.revision !== revision) {
      const confirmed = await drafts.save(fetch, token, model.draftTestId, revision, previous.content);
      if (!confirmed.isOk) {
        failure(confirmed, captured);
        return;
      }
      savedContent = previous.signature;
      revision = confirmed.revision;
      publication.restore(confirmed);
    }
    unconfirmed = undefined;
  }

  async function save() {
    const captured = signature;
    error = "";
    fieldErrors = [];
    notice = "";
    failedSnapshot = undefined;
    saving = true;
    try {
      if (unconfirmed) {
        await reconcile(unconfirmed, captured);
        // flush() will write any edits made after the unconfirmed request.
        return;
      }
      const snapshot = $state.snapshot(content);
      snapshot.name = snapshot.name?.trim();
      if (!snapshot.name || snapshot.name.length > 200)
        throw new Error("Пустое имя теста не будет сохранено. Введите название от 1 до 200 символов.");
      if (snapshot.settings.resultVisibility.mode !== "VisibleAfterDate") snapshot.settings.resultVisibility.at = null;
      if (snapshot.settings.correctAnswersVisibility.mode !== "AfterDate")
        snapshot.settings.correctAnswersVisibility.at = null;
      if (managed) snapshot.settings.attemptDurationSeconds = null;
      if (managed) {
        const invalidTime = snapshot.questions.findIndex(
          (question) => question.questionDurationSeconds != null && !Number.isInteger(question.questionDurationSeconds)
        );
        if (invalidTime !== -1) throw new Error(`Укажите время на вопрос ${invalidTime + 1} целым числом секунд.`);
      }
      const saved = await drafts.save(fetch, token, model.draftTestId, revision, snapshot);
      if (!saved.isOk) {
        if (writeUnconfirmed(saved)) unconfirmed = { content: snapshot, signature: captured };
        failure(saved, captured);
        return;
      }
      savedContent = captured;
      revision = saved.revision;
      publication.restore(saved);
      notice = "Черновик сохранён";
    } catch (reason) {
      failedSnapshot = captured;
      error = reason instanceof Error ? reason.message : "Ошибка сохранения.";
    } finally {
      saving = false;
      request = undefined;
    }
  }
</script>

{#snippet saveStatus()}
  <div class="save-status" class:failed={!!failedSnapshot && dirty && !saving}>
    <span role="status">
      {#if pending}Загрузка файлов…
      {:else if saving}Сохранение…
      {:else if failedSnapshot && dirty}Не удалось сохранить
      {:else if dirty}Есть изменения
      {:else}<Icon data={CheckmarkCircle02Icon} size={19} />{notice || "Сохранено"}{/if}
    </span>
    {#if failedSnapshot && dirty && !saving}<button disabled={!!pending} onclick={() => flush()}
        ><Icon data={ReloadIcon} size={18} />Повторить</button
      >{/if}
  </div>
{/snippet}

<svelte:head><title>{content.name || "Без названия"} · Конструктор теста</title></svelte:head>
<div
  class="builder"
  inert={!!navigating.to && navigating.to.url.pathname !== page.url.pathname}
  class:main={tab === "main"}
>
  <h1 class="visually-hidden">Конструктор теста · {content.name || "Без названия"}</h1>
  <PageTabs label="Редактирование теста" items={tabs} current={tab}>
    {#snippet trailing()}{#if tab === "questions"}{@render saveStatus()}{/if}{/snippet}
  </PageTabs>
  {#if error && tab !== "publication"}
    <div role="alert" class="error">
      {error}
      {#each fieldErrors as item}
        {@const index = item.question}
        {#if index !== undefined}<button onclick={() => select(index)}>Вопрос {index + 1} · {item.message}</button
          >{:else}<p>{item.message}</p>{/if}
      {/each}
    </div>
  {/if}
  <div class="body" bind:this={body}>
    {#if tab === "questions"}
      {#if active}
        <div class="questions">
          <div class="navigation">
            <button
              class="back"
              aria-label="К списку вопросов"
              disabled={!!pending}
              onclick={() => switchTab("questions")}
              ><Icon data={ArrowLeft02Icon} /><span>К списку<span class="full-label">{" "}вопросов</span></span></button
            >
            <h2 aria-live="polite">Вопрос {current + 1} <span>из {content.questions.length}</span></h2>
            <button
              class="step"
              title="Предыдущий вопрос"
              aria-label="Предыдущий вопрос"
              disabled={!!pending || !cursor?.previous}
              onclick={() => switchTab("questions", cursor?.previous)}><Icon data={ArrowLeft02Icon} /></button
            >
            <button
              class="step"
              title="Следующий вопрос"
              aria-label="Следующий вопрос"
              disabled={!!pending || !cursor?.next}
              onclick={() => switchTab("questions", cursor?.next)}><Icon data={ArrowRight02Icon} /></button
            >
          </div>
          {#key active.questionId}
            <div class="workbench">
              <QuestionSettings
                bind:question={content.questions[current]}
                {managed}
                disabled={!!pending}
                atLimit={content.questions.length >= questionLimit}
                duplicate={() => addQuestions([active])}
                remove={() => removeDialog.open()}
              />
              <ContentEditor
                bind:this={questionEditor}
                bind:linked
                value={active}
                {token}
                change={(items) => changeBlocks(active, items)}
                bind:pending={pendingBlocks}
              >
                {#snippet answers()}
                  <QuestionEditor bind:question={content.questions[current]} {token} {upload} />
                {/snippet}
                {#snippet sample()}
                  {#key JSON.stringify( [active.kind, active.choices?.map((c) => c.id), active.items?.map((c) => c.id), active.categories?.map((c) => c.id)] )}
                    <QuestionAnswer
                      {token}
                      inline
                      question={{
                        questionId: active.questionId,
                        position: current,
                        maxScore: active.maxPoints,
                        answerPresentation: {
                          kind: active.kind,
                          choices: active.choices ?? [],
                          items: active.items ?? [],
                          categories: active.categories ?? []
                        }
                      }}
                      allowAnswerEditing
                      locked={false}
                      save={async () => {}}
                    />
                  {/key}
                {/snippet}
              </ContentEditor>
            </div>
          {/key}
        </div>
      {:else if content.questions.length}
        <QuestionList
          questions={content.questions}
          bind:query
          bind:scrollTop
          {selectedId}
          {select}
          create={() => addQuestions()}
          importJson={() => jsonDialog.open()}
          importBank={() => bankDialog.open()}
        />
      {:else}
        <div class="empty">
          <h2>Добавьте первый вопрос</h2>
          <p class="quiet">Создайте задание или выберите готовое из банка.</p>
          <div class="line">
            <button class="primary" onclick={() => addQuestions()}><Icon data={Add01Icon} />Создать вопрос</button>
            <button onclick={() => jsonDialog.open()}>Импорт JSON</button>
            <button onclick={() => bankDialog.open()}><Icon data={BookOpen01Icon} />Из банка</button>
          </div>
        </div>
      {/if}
    {:else if tab === "structure"}
      <Structure bind:this={structure} bind:content {bank} edit={select} bind:activeId={positionId} />
    {:else if tab === "publication"}
      <Publication
        {content}
        {token}
        {publication}
        syncFailure={dirty && failedSnapshot ? { error, issues: fieldErrors } : undefined}
        synchronizing={saving || (dirty && !failedSnapshot)}
        check={preview}
        {fix}
        {assign}
      />
    {:else}
      <MainSettings bind:this={mainSettings} changes={main.changes} serverErrors={main.serverErrors} {token} />
    {/if}
  </div>
  {#if tab === "structure"}
    <footer>{@render saveStatus()}</footer>
  {:else if tab !== "publication" && tab !== "questions"}
    <MainChanges
      changes={main.changes}
      {token}
      save={saveMain}
      focusError={() => void mainSettings?.focusFirstError()}
    />
  {/if}
</div>
<JsonImport
  bind:this={jsonDialog}
  {token}
  available={questionLimit - Math.max(content.questions.length, content.structure.length)}
  apply={importQuestions}
/>
<QuestionBank bind:this={bankDialog} {bank} available={questionLimit - content.questions.length} add={addQuestions} />
<Dialog bind:this={removeDialog} label={"Удалить вопрос " + (current + 1) + "?"}>
  <p class="break">{active?.content?.slice(0, 200) || "Без текста"}</p>
  <p class="quiet">Вопрос исчезнет из теста и всех групп случайного выбора.</p>
  {#snippet actions()}
    <button onclick={() => removeDialog.close()}>Отмена</button>
    <button class="danger" onclick={deleteQuestion}>Удалить вопрос</button>
  {/snippet}
</Dialog>
<Dialog bind:this={leave} label="Выйти из конструктора?" blocked={saving} onclose={() => (proceed = undefined)}>
  <p>
    {pending
      ? "Дождитесь загрузки файлов или выйдите без сохранения."
      : dirty || saving
        ? "В тесте есть несохранённые изменения."
        : "Все изменения сохранены."}
  </p>
  {#if error}<p class="field-error" role="alert">{error}</p>{/if}
  {#snippet actions()}
    <button disabled={saving} onclick={() => leave.close()}>Остаться</button>
    {#if dirty}<button disabled={saving} class="danger" onclick={() => leaveDraft(true)}>Выйти без сохранения</button
      >{/if}
    <button class="primary" disabled={saving || !!pending} onclick={() => leaveDraft()}
      >{dirty ? "Сохранить и выйти" : "Выйти"}</button
    >
  {/snippet}
</Dialog>

<style>
  .builder {
    height: calc(var(--workspace-height, 100dvh) - 2 * var(--page-padding));
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .builder.main {
    height: calc(var(--workspace-height, 100dvh) - var(--page-padding));
    margin-bottom: calc(-1 * var(--page-padding));
  }
  footer {
    display: flex;
    align-items: center;
  }
  .body :global(:focus-visible) {
    outline-width: 0.125rem;
    outline-offset: -0.125rem;
  }
  .body :global(:is(button.primary, input[type="checkbox"]:checked):focus-visible) {
    outline-color: var(--surface);
    outline-offset: -0.1875rem;
  }
  .body {
    flex: 1;
    min-height: 0;
    overflow: auto;
    scrollbar-width: thin;
  }
  .questions {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    height: 100%;
    min-height: 22rem;
  }
  .workbench {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    min-height: 0;
    min-width: 0;
    container-type: inline-size;
  }
  .navigation,
  .save-status,
  .save-status span {
    display: flex;
    align-items: center;
    gap: 0.5rem;
  }
  .navigation {
    padding-top: 1rem;
    flex-wrap: wrap;
  }
  .navigation h2 {
    min-width: 8em;
    margin: 0 0.5rem 0 1rem;
    font-variant-numeric: tabular-nums;
    font-size: 1.5rem;
  }
  .navigation h2 span {
    font-weight: 450;
    color: var(--muted);
  }
  .navigation button {
    min-height: 2.5rem;
  }
  .step {
    width: 2.5rem;
    padding: 0;
  }
  .save-status {
    min-height: 2.5rem;
    font-size: 0.875rem;
    color: var(--muted);
  }
  footer .save-status {
    min-height: 0;
  }
  .save-status :global(svg) {
    color: var(--success);
  }
  .save-status.failed {
    color: var(--danger);
  }
  .save-status button :global(svg) {
    color: currentColor;
  }
  @media (prefers-reduced-motion: no-preference) {
    .workbench {
      animation: reveal var(--motion-move);
    }
  }
  @keyframes reveal {
    from {
      opacity: 0;
    }
  }
  .empty {
    height: 100%;
    display: grid;
    align-content: center;
    justify-items: center;
    gap: 1rem;
  }
  footer {
    justify-content: space-between;
    padding-top: 0.625rem;
    border-top: 1px solid var(--border);
    font-size: 0.875rem;
    color: var(--muted);
  }
  .error {
    max-height: 8rem;
    overflow: auto;
  }
  .error button {
    margin: 0.25rem;
  }
  @media (width < 48rem) {
    .save-status {
      min-height: 1.75rem;
    }
    .navigation {
      padding-top: 0.5rem;
      gap: 0.25rem;
    }
    .navigation h2 {
      margin: 0 auto;
      min-width: 0;
      font-size: 1.125rem;
    }
    .navigation .back {
      padding-inline: 0.5rem;
      gap: 0.25rem;
    }
    .full-label {
      display: none;
    }
  }
</style>
