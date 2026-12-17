<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import { untrack, tick, onDestroy, onMount } from "svelte";
  import { recovery } from "$lib/ts/recovery";
  import { beforeNavigate, goto } from "$app/navigation";
  import { navigating, page } from "$app/state";
  import PageTabs from "./PageTabs.svelte";
  import Dialog from "./Dialog.svelte";
  import SavePanel from "./draft/SavePanel.svelte";
  import { fixedSlots, refreshFilters } from "./draft/structure";
  import { panelLabels, type Panel } from "./content/panel-layout.svelte";
  import MainChanges from "./draft/MainChanges.svelte";
  import Publication from "./draft/Publication.svelte";
  import { logout } from "$lib/ts/navigation";
  import JsonImport from "./draft/JsonImport.svelte";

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
    LeftToRightListNumberIcon,
    ViewIcon,
    Edit02Icon,
    SourceCodeIcon,
    Link01Icon,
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
  let fieldErrors = $state<Issue[]>([]);
  let revisionConflict = $state(false);
  let failedSnapshot = $state<string>();
  let unconfirmed = $state.raw<{ content: TestContent; signature: string }>();
  let request: Promise<void> | undefined;
  let review: Dialog;
  let reviewing = $state(false);
  $effect.pre(() => refreshFilters(content));
  const signature = $derived(JSON.stringify(content));
  $effect(() => {
    if (reviewing || !dirty || saving || pending || publishing || signature === failedSnapshot) return;
    const id = setTimeout(() => void flush(), 8000);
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
    const next = $state.snapshot(content);
    next.questions.push(...questions);
    refreshFilters(next);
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
  const panelIcons = { preview: ViewIcon, editor: Edit02Icon, json: SourceCodeIcon };
  const tools: Panel[] = ["preview", "editor", "json"];
  const panels = $derived(questionEditor?.visiblePanels() ?? []);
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
    void current;
    body.scrollTop = 0;
  });

  function switchTab(key: string, id?: string) {
    if (pending) return;
    if (key === "main" && (dirty || saving)) {
      const url = draftTabUrl(page.url.href, key);
      const from = page.url.href;
      return flush().then((ok) => {
        if (ok && !disposed && page.url.href === from) return goto(url, { replace: true, reset: false });
      });
    }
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
      error = "";
      fieldErrors = [];
      failedSnapshot = undefined;
    });
  }
  let savedContent = $state(untrack(() => JSON.stringify(content)));
  const dirty = $derived(!!unconfirmed || signature !== savedContent || pending > 0);
  const backup = untrack(() =>
    recovery<{ revision: number; content: TestContent }>(page.data.account?.user.userId, "draft." + model.draftTestId)
  );
  const local = untrack(() => backup.read());
  let storageError = $state(false);
  let resetKey = $state(0);
  let recovered = $state(false);
  let stale = $state(!!local && local.revision !== untrack(() => revision));
  function openLatest() {
    if (pending || saving) return;
    // A different tab may have cleared storage after saving its own revision.
    // Persist this window's work before opening the server copy and offering the choice.
    storageError = !backup.write({ revision, content });
    if (!storageError) window.location.reload();
  }
  function restore() {
    const copy = local?.content;
    if (copy && Array.isArray(copy.questions) && Array.isArray(copy.structure) && copy.settings) {
      // Only restore fields edited by the questions and structure panels.
      content.questions = copy.questions;
      content.structure = copy.structure;
      content.settings.questionOrder = copy.settings.questionOrder;
      resetKey++;
      recovered = true;
    }
    stale = false;
  }
  untrack(() => {
    if (!stale) restore();
  });
  $effect(() => {
    if (stale) return;
    if (!dirty) recovered = false;
    storageError = !backup.write(dirty ? { revision, content } : undefined);
  });
  beforeNavigate((nav) => {
    if (nav.willUnload || !nav.to) return;
    if (
      leaving ||
      main.changes.dirty ||
      main.changes.saving ||
      (!dirty && !saving) ||
      nav.to?.url.pathname === page.url.pathname
    )
      return;
    nav.cancel();
    const url = nav.to.url;
    if (nav.type === "popstate") proceed = () => history.go(nav.delta);
    else if (url.pathname === "/login") proceed = () => void logout();
    else proceed = () => void goto(url);
    leave.open();
  });
  async function leaveDraft(discard = false) {
    if (!discard && !(await flush())) return;
    if (discard) backup.write(undefined);
    const next = proceed;
    leave.close();
    leaving = true;
    next?.();
  }
  function select(index: number) {
    const id = content.questions[index]?.questionId;
    if (id)
      void switchTab("questions", id)?.then(() => {
        if (active?.questionId === id)
          document.querySelector<HTMLElement>(".builder .back")?.focus({ preventScroll: true });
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
    revisionConflict = result.errKey === "DraftRevisionChanged";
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
    } catch (reason) {
      failedSnapshot = captured;
      error = reason instanceof Error ? reason.message : "Ошибка сохранения.";
    } finally {
      saving = false;
      request = undefined;
    }
  }

  const previous = $derived(JSON.parse(savedContent) as TestContent);
  const changes = $derived.by(() => {
    const old = new Map(previous.questions.map((q) => [q.questionId, q]));
    const list: string[] = [];
    for (const [i, q] of content.questions.entries()) {
      const before = old.get(q.questionId);
      if (!before || JSON.stringify(q) !== JSON.stringify(before))
        list.push((before ? "Изменён" : "Добавлен") + " вопрос " + (i + 1) + " · " + (q.content || "Без текста"));
      old.delete(q.questionId);
    }
    for (const q of old.values()) list.push("Удалён вопрос · " + (q.content || "Без текста"));
    if (JSON.stringify(previous.structure) !== JSON.stringify(content.structure))
      list.push("Изменена структура · вопросов в варианте: " + content.structure.length);
    if (previous.settings.questionOrder !== content.settings.questionOrder)
      list.push("Изменён порядок выдачи вопросов");
    return list;
  });
  function revert() {
    content = JSON.parse(savedContent);
    resetKey++;
    review.close();
  }
  function shortcut(event: KeyboardEvent) {
    if (tab !== "questions" && tab !== "structure") return;
    if ((event.ctrlKey || event.metaKey) && event.code === "KeyS" && !event.shiftKey && !event.altKey) {
      event.preventDefault();
      if (!pending && dirty && !saving && !document.querySelector("dialog[open]")) void flush();
    }
  }
</script>

<svelte:window onkeydown={shortcut} />
{#snippet navigation()}
  <button
    class="back"
    title="Все вопросы"
    aria-label="Все вопросы"
    disabled={!!pending}
    onclick={() => switchTab("questions")}
  >
    <Icon data={LeftToRightListNumberIcon} /><span>Все вопросы</span>
  </button>
  <strong aria-live="polite" aria-label="Текущий вопрос">{current + 1} / {content.questions.length}</strong>
  <button
    class="tool"
    title="Предыдущий вопрос"
    aria-label="Предыдущий вопрос"
    disabled={!!pending || !cursor?.previous}
    onclick={() => switchTab("questions", cursor?.previous)}><Icon data={ArrowLeft02Icon} /></button
  >
  <button
    class="tool"
    title="Следующий вопрос"
    aria-label="Следующий вопрос"
    disabled={!!pending || !cursor?.next}
    onclick={() => switchTab("questions", cursor?.next)}><Icon data={ArrowRight02Icon} /></button
  >
  <span class="divider"></span>
  {#each tools as panel}
    {@const checked = panels.includes(panel)}
    <button
      class="tool"
      title={panelLabels[panel]}
      aria-label={panelLabels[panel]}
      aria-pressed={checked}
      disabled={checked && panels.length === 1}
      onclick={() => questionEditor?.togglePanel(panel)}
    >
      <Icon data={panelIcons[panel]} size={20} />
    </button>
  {/each}
  <button
    class="tool"
    title="Связать прокрутку"
    aria-label="Связать прокрутку"
    aria-pressed={linked}
    disabled={!panels.includes("preview") || !panels.includes("editor")}
    onclick={() => questionEditor?.toggleLink()}
  >
    <Icon data={Link01Icon} size={20} />
  </button>
  <span class="divider end"></span>
{/snippet}

<svelte:head><title>{content.name || "Без названия"} · Конструктор теста</title></svelte:head>
<div class="builder" inert={!!navigating.to && navigating.to.url.pathname !== page.url.pathname}>
  <h1 class="visually-hidden">Конструктор теста · {content.name || "Без названия"}</h1>
  <PageTabs label="Редактирование теста" items={tabs} current={tab} />
  {#if stale}
    <div class="line notice" role="status">
      После последней правки на устройстве тест изменился на сервере. Заменить вопросы и структуру локальной копией?
      <button onclick={restore}>Восстановить</button>
      <button onclick={() => (stale = false)}>Оставить данные сервера</button>
    </div>
  {:else if storageError && dirty}
    <p class="field-error" role="alert">Локальная копия недоступна. Сохраните тест перед выходом.</p>
  {:else if recovered && dirty}
    <p class="notice" role="status">Восстановлены вопросы и структура с этого устройства.</p>
  {/if}
  {#if error && tab !== "publication"}
    <div role="alert" class="error">
      {error}
      {#if revisionConflict}<button disabled={saving || !!pending || storageError} onclick={openLatest}
          >Открыть свежую редакцию</button
        >{/if}
      {#each fieldErrors as item}
        {@const index = item.question}
        {#if index !== undefined}<button onclick={() => select(index)}>Вопрос {index + 1} · {item.message}</button
          >{:else}<p>{item.message}</p>{/if}
      {/each}
    </div>
  {/if}
  <div class="body" inert={stale} bind:this={body}>
    {#if tab === "questions"}
      {#if active}
        <div class="questions">
          {#key active.questionId + ":" + resetKey}
            <div class="workbench">
              <QuestionSettings
                categories={[
                  ...new Set(content.questions.flatMap((q) => (q.category?.trim() ? [q.category.trim()] : [])))
                ]}
                bind:question={content.questions[current]}
                {managed}
                disabled={!!pending}
                atLimit={content.questions.length >= questionLimit}
                duplicate={() => addQuestions([{ ...active, bankSource: undefined }])}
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
        fillStructure={() => {
          if (content.structure.length || pending || saving || publishing || !content.questions.length) return;
          content.structure = fixedSlots(content.questions);
          void preview();
        }}
        check={preview}
        {fix}
        {assign}
      />
    {:else}
      <MainSettings bind:this={mainSettings} changes={main.changes} serverErrors={main.serverErrors} {token} />
    {/if}
  </div>
  {#if tab === "structure" || tab === "questions"}
    <SavePanel
      {dirty}
      {saving}
      pending={!!pending}
      failed={!!failedSnapshot}
      summary={failedSnapshot ? "Не удалось сохранить" : "Черновик изменён"}
      tools={active ? navigation : undefined}
      save={() => flush()}
      review={() => {
        reviewing = true;
        review.open();
      }}
    />
  {:else if tab !== "publication" && tab !== "questions"}
    <MainChanges
      draftId={model.draftTestId}
      changes={main.changes}
      {token}
      save={saveMain}
      focusError={() => void mainSettings?.focusFirstError()}
    />
  {/if}
</div>
<Dialog bind:this={review} label="Изменения в тесте" onclose={() => (reviewing = false)}>
  {#if reviewing}
    {#each changes as item}<p class="break">{item}</p>{/each}
    {#if unconfirmed}<p>Сохранение не подтверждено. Повторите сохранение.</p>{/if}
  {/if}
  {#snippet actions()}
    <button disabled={!!unconfirmed || saving} onclick={revert}>Откатить всё</button>
    <button
      class="primary"
      onclick={() => {
        review.close();
        void flush();
      }}>Сохранить</button
    >
  {/snippet}
</Dialog>
<JsonImport
  bind:this={jsonDialog}
  {token}
  available={questionLimit - content.questions.length}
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
    {#if error && revisionConflict}
      <button class="primary" disabled={saving || !!pending || storageError} onclick={openLatest}
        >Открыть свежую редакцию</button
      >
    {:else}
      <button class="primary" disabled={saving || !!pending} onclick={() => leaveDraft()}
        >{dirty ? "Сохранить и выйти" : "Выйти"}</button
      >
    {/if}
  {/snippet}
</Dialog>

<style>
  .builder {
    height: calc(var(--workspace-height, 100dvh) - var(--page-padding));
    container: builder / inline-size;
    margin-bottom: calc(-1 * var(--page-padding));
    display: flex;
    flex-direction: column;
    min-width: 0;
  }
  .builder > :global(.bar) {
    flex: none;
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
    height: 100%;
    min-height: 22rem;
  }
  .workbench {
    height: 100%;
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    min-height: 0;
    min-width: 0;
    container-type: inline-size;
  }
  .tool,
  .back {
    padding: 0;
    width: 2.4rem;
    min-height: 2.4rem;
    border: 0;
    color: var(--muted);
    background: transparent;
  }
  .back {
    width: auto;
    padding-inline: 0.5rem;
    font-size: 0.875rem;
  }
  .tool[aria-pressed="true"] {
    background: var(--primary-tint);
    color: var(--primary);
  }
  .tool[aria-pressed="true"]:enabled:hover {
    background: var(--primary);
    color: var(--surface);
  }
  .divider {
    height: 1.5rem;
    width: 1px;
    background: var(--border);
    margin: 0 0.35rem;
  }
  strong {
    white-space: nowrap;
    font-variant-numeric: tabular-nums;
    margin: 0 0.45rem;
    font-weight: 600;
  }
  @container builder (width < 70rem) {
    .back span {
      display: none;
    }
    .back {
      width: 2.4rem;
    }
  }
  @container builder (width < 57rem) {
    .end {
      display: none;
    }
  }
  @container builder (width < 26rem) {
    .tool,
    .back {
      width: auto;
      padding: 0;
      flex: 1;
      min-width: 0;
    }
    strong,
    .divider {
      margin: 0;
    }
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
  .error {
    max-height: 8rem;
    overflow: auto;
  }
  .error button {
    margin: 0.25rem;
  }
</style>
