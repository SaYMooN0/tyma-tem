<script lang="ts">
  import { untrack } from "svelte";
  import { page } from "$app/state";
  import { recovery } from "$lib/ts/recovery";
  import { mergeScores, scoreEdits, type Edit } from "./score-edits";
  import Dialog from "../Dialog.svelte";
  import SavePanel from "../draft/SavePanel.svelte";
  import { changeCount } from "../draft/main-form";
  import { beforeNavigate, goto } from "$app/navigation";
  import ConfirmAction from "../ConfirmAction.svelte";
  import { changeQuery, logout } from "$lib/ts/navigation";
  import { failureText } from "$lib/ts/backend-result";
  import { ApiGradingService as grading, type Grading } from "$lib/ts/backend/grading";
  import ContentReader from "../content/ContentReader.svelte";
  import ReviewAnswer from "../history/ReviewAnswer.svelte";
  import Journal from "../Journal.svelte";
  import { points } from "../history/review";
  import { nextWork } from "./sheet";
  import Icon from "../Icon.svelte";
  import { ArrowLeft02Icon, BookOpen01Icon } from "$lib/icons/ui";

  let {
    token,
    sessionId,
    attemptId,
    queue,
    attempts,
    name,
    studentId = $bindable(),
    saved
  }: {
    token: string;
    sessionId: string;
    attemptId: string;
    queue: string[];
    attempts: string[];
    name: string;
    studentId: string;
    saved: (next: string | null) => Promise<void>;
  } = $props();
  const backup = untrack(() =>
    recovery<Edit[]>(page.data.account?.user.userId, "grades." + sessionId + "." + attemptId)
  );
  let storageError = $state(false);
  let review = $state<Dialog>();
  let form = $state<HTMLFormElement>();
  let work = $state.raw<Grading>();
  let scores = $state<Record<string, number | undefined>>({});
  let saving = $state(false);
  let error = $state("");
  let notice = $state("");
  let journal = $state(false);
  let retry = $state(0);
  const next = $derived(nextWork(queue, attemptId) ?? attempts[attempts.indexOf(attemptId) + 1]);
  const questions = $derived(work?.questions ?? []);
  let conflicts = $state<string[]>([]);
  const edits = $derived(scoreEdits(questions, scores, conflicts));
  const unsaved = $derived(edits.length > 0);
  $effect(() => {
    if (work) storageError = !backup.write(unsaved ? edits : undefined);
  });
  const missing = $derived(questions.filter((q) => scores[q.questionId] == null));
  const invalidScores = $derived(
    new Set(
      questions
        .filter((q) => {
          const score = scores[q.questionId];
          return score == null ? q.score != null : score < 0 || score > q.maxScore;
        })
        .map((q) => q.questionId)
    )
  );
  const total = $derived(
    points({
      score: questions.reduce((sum, q) => sum + (scores[q.questionId] ?? 0), 0),
      maxScore: questions.reduce((sum, q) => sum + q.maxScore, 0)
    })
  );
  let pendingRead: AbortController | undefined;
  let disposed = false;

  function apply(response: Grading, refresh = false) {
    if (response.attemptId !== attemptId || response.sessionId !== sessionId) {
      error = "Полученные данные не относятся к выбранной попытке.";
      return false;
    }
    if (refresh && work && response.revision <= work.revision) return false;
    const local = refresh ? (work ? edits : backup.read()) : undefined;
    const merged = mergeScores(response.questions, local ?? []);
    if (refresh && work) notice = "Баллы на сервере обновлены";
    else if (local?.length && scoreEdits(response.questions, merged.scores, merged.conflicts).length)
      notice = "Восстановлены баллы с этого устройства";
    work = response;
    studentId = response.studentId;
    scores = merged.scores;
    conflicts = merged.conflicts;
    return true;
  }
  function resolve(keepLocal: boolean) {
    if (!keepLocal)
      for (const q of questions) if (conflicts.includes(q.questionId)) scores[q.questionId] = q.score ?? undefined;
    conflicts = [];
    notice = keepLocal ? "Проверьте и сохраните свои баллы" : "Приняты баллы с сервера";
  }
  async function load() {
    pendingRead?.abort();
    pendingRead = new AbortController();
    const { signal } = pendingRead;
    const response = await grading.read(fetch, token, attemptId, AbortSignal.any([signal, AbortSignal.timeout(15000)]));
    if (signal.aborted || disposed) return;
    if (response.isOk) {
      if (!unsaved) error = "";
      if (apply(response, true)) error = "";
    } else if (response.errKey.endsWith("NotFound")) {
      error = "Работа ещё недоступна для проверки. Дождитесь сдачи и обработки результатов.";
      if (!work) timer = window.setTimeout(() => retry++, 5000);
    } else error = failureText(response);
  }
  let timer: number;
  $effect(() => {
    void retry;
    disposed = false;
    void load();
    const refresh = () => {
      if (!saving && !document.hidden) void load();
    };
    window.addEventListener("online", refresh);
    window.addEventListener("focus", refresh);
    document.addEventListener("visibilitychange", refresh);
    return () => {
      disposed = true;
      pendingRead?.abort();
      clearTimeout(timer);
      window.removeEventListener("online", refresh);
      window.removeEventListener("focus", refresh);
      document.removeEventListener("visibilitychange", refresh);
    };
  });
  // Ordinary navigation needs no interruption. Ask only when the device refused to keep a copy.
  let leave: ConfirmAction;
  let leaving = false;
  beforeNavigate((nav) => {
    if (nav.willUnload || !nav.to || leaving || !unsaved || !storageError) return;
    nav.cancel();
    const url = nav.to.url;
    void leave
      .ask({
        title: "Выйти без сохранения?",
        message: "Браузер не смог сохранить черновик. Введённые баллы будут потеряны.",
        accept: "Выйти без сохранения",
        danger: true
      })
      .then(async (ok) => {
        if (!ok) return;
        leaving = true;
        if (nav.type === "popstate") history.go(nav.delta);
        else {
          try {
            if (url.pathname === "/login") await logout();
            else await goto(url);
          } finally {
            leaving = false;
          }
        }
      });
  });
  function shortcut(event: KeyboardEvent) {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey || event.code !== "KeyS") return;
    event.preventDefault();
    if (event.repeat || event.isComposing || document.querySelector("dialog[open]")) return;
    void submit();
  }
  function focusScore(id: string) {
    const field = document.getElementById(id);
    field?.focus({ preventScroll: true });
    field?.scrollIntoView({ block: "center" });
  }
  function undo(id?: string) {
    for (const q of questions) if (!id || id === q.questionId) scores[q.questionId] = q.score ?? undefined;
    notice = error = "";
    if (!unsaved) review?.close();
  }
  async function submit(advance = false) {
    if (saving || !work || !unsaved || conflicts.length) return;
    const invalid = form?.querySelector<HTMLInputElement>("input:invalid");
    if (invalid) {
      focusScore(invalid.id);
      error =
        "Вопрос " +
        (questions.findIndex((q) => q.questionId === invalid.id) + 1) +
        " · Укажите баллы от 0 до " +
        invalid.max +
        ".";
      return;
    }
    const target = advance && !missing.length ? next : null;
    const changes = questions.flatMap((q) => {
      const score = scores[q.questionId];
      return score != null && score !== q.score ? [{ questionId: q.questionId, score }] : [];
    });
    if (!changes.length) return;
    pendingRead?.abort();
    saving = true;
    error = "";
    notice = "";
    try {
      const response = await grading.save(fetch, token, attemptId, work.revision, changes);
      if (disposed) return;
      if (!response.isOk) {
        if (response.errKey === "GradingConflict") {
          await load();
          if (!conflicts.length && !error && unsaved)
            notice = "Баллы обновлены. Проверьте и сохраните оставшиеся изменения.";
        } else error = failureText(response);
        return;
      }
      if (!apply(response)) return;
      notice = "";
      await saved(response.grade ? (target ?? null) : null);
    } finally {
      saving = false;
    }
  }
</script>

<svelte:window onkeydown={shortcut} />
<ConfirmAction bind:this={leave} />
<div class="spread">
  <button onclick={() => changeQuery("attempt", null)} disabled={saving}
    ><Icon data={ArrowLeft02Icon} />Вернуться к ведомости</button
  >
  {#if work}
    <button aria-expanded={journal} onclick={() => (journal = !journal)}
      ><Icon data={BookOpen01Icon} />{journal ? "Скрыть журнал" : "Журнал попытки"}</button
    >
  {/if}
</div>
{#if work}
  <div class="spread">
    <div>
      <h1>{name}</h1>
      <p class="quiet">Попытка №{work.attemptNumber} · Вопросов {questions.length}</p>
    </div>
  </div>
  {#if journal}<Journal {token} {sessionId} {attemptId} questions={questions.map((q) => q.questionId)} />{/if}
  <form
    bind:this={form}
    novalidate
    onsubmit={(event) => {
      event.preventDefault();
      void submit();
    }}
    oninput={() => {
      notice = "";
      error = "";
    }}
  >
    {#each questions as question, index (question.questionId)}
      {@const id = question.questionId}
      <article>
        <div class="stack">
          <h2>
            Вопрос {index + 1}
            {#if question.scoreSource !== "Automatic"}<span>Ручная проверка</span>{/if}
          </h2>
          <ContentReader value={question} {token} />
          <div class="comparison">
            <section>
              <h3>Ответ студента</h3>
              <ReviewAnswer answer={question.studentAnswer} presentation={question.answerPresentation} {token} />
            </section>
            {#if question.expectedAnswer != null}
              <section>
                <h3>Эталон</h3>
                <ReviewAnswer answer={question.expectedAnswer} presentation={question.answerPresentation} {token} />
              </section>
            {/if}
          </div>
          {#if question.explanation}<details>
              <summary>Комментарий к вопросу</summary>
              <p class="question-text">{question.explanation}</p>
            </details>{/if}
        </div>
        {#if question.scoreSource === "Automatic"}
          <div class="automatic">
            <strong class="numeric">{points({ score: question.score ?? 0, maxScore: question.maxScore })}</strong><small
              >Автоматически</small
            >
          </div>
        {:else}
          <label class:changed={scores[id] !== (question.score ?? undefined)}>
            Баллы из {question.maxScore}
            <input
              {id}
              aria-label={"Вопрос " + (index + 1) + " · Баллы из " + question.maxScore}
              type="number"
              min="0"
              max={question.maxScore}
              disabled={saving}
              aria-invalid={invalidScores.has(id)}
              aria-describedby={invalidScores.has(id) ? id + "-range" : undefined}
              inputmode="decimal"
              step="any"
              required={question.score != null}
              placeholder="—"
              bind:value={scores[id]}
            />
            {#if invalidScores.has(id)}
              <small id={id + "-range"} class="field-error" role="status">Введите от 0 до {question.maxScore}</small>
            {:else if scores[id] !== (question.score ?? undefined)}
              <small>Было {question.score ?? "—"}</small>
            {/if}
          </label>
        {/if}
      </article>
    {/each}
  </form>
  <div class="bar">
    {#if conflicts.length}
      <div class="conflict" role="alert">
        <strong>Баллы изменились в другой вкладке</strong>
        <div class="differences">
          {#each questions as q, i}
            {#if conflicts.includes(q.questionId)}
              <p>Вопрос {i + 1} · На сервере {q.score ?? "—"} · У вас {scores[q.questionId] ?? "—"}</p>
            {/if}
          {/each}
        </div>
        <div class="line">
          <button type="button" onclick={() => resolve(false)}>Принять с сервера</button>
          <button type="button" onclick={() => resolve(true)}>Оставить мои баллы</button>
        </div>
      </div>
    {:else}
      <SavePanel
        dirty={unsaved}
        incomplete={missing.length > 0}
        {saving}
        failed={!!error}
        summary={changeCount(edits.length)}
        save={() => submit()}
        review={() => review?.open()}
      >
        {#snippet tools()}
          <div class="line totals">
            {#if invalidScores.size}
              <button onclick={() => focusScore([...invalidScores][0])}>Проверьте баллы · {invalidScores.size}</button>
            {:else}
              <strong class="numeric">{total}</strong>
            {/if}
            {#if next}
              {#if unsaved && !missing.length && !invalidScores.size}
                <button disabled={saving} onclick={() => submit(true)}>Сохранить и дальше</button>
              {:else if !unsaved}
                <button disabled={saving} onclick={() => saved(next ?? null)}>Следующая работа</button>
              {/if}
            {/if}
            {#if missing.length}
              <button disabled={saving} onclick={() => focusScore(missing[0].questionId)}
                >Без баллов · {missing.length}</button
              >
            {/if}
          </div>
        {/snippet}
        {#snippet failure()}
          {#if error}<span class="field-error" role="alert"
              >{error}
              {#if !unsaved}<button onclick={() => retry++}>Повторить</button>{/if}
            </span>
          {:else if notice}<small>{notice}</small>{/if}
        {/snippet}
      </SavePanel>
    {/if}
    {#if storageError && unsaved}
      <small class="field-error" role="alert">Черновик недоступен. Сохраните баллы до выхода.</small>
    {/if}
  </div>
  <Dialog bind:this={review} label="Изменения баллов" framed blocked={saving}>
    {#each questions as q, i (q.questionId)}
      {#if scores[q.questionId] !== (q.score ?? undefined)}
        <div class="spread change">
          <button
            onclick={() => {
              review?.close();
              focusScore(q.questionId);
            }}>Вопрос {i + 1}</button
          >
          <span class="numeric"
            >{q.score?.toLocaleString("ru", { maximumFractionDigits: 10 }) ?? "—"} → {scores[
              q.questionId
            ]?.toLocaleString("ru", { maximumFractionDigits: 10 }) ?? "—"}</span
          >
          <button aria-label={"Откатить изменение в вопросе " + (i + 1)} onclick={() => undo(q.questionId)}
            >Откатить</button
          >
        </div>
      {/if}
    {/each}
    {#if edits.length > 1}
      <button onclick={() => undo()}>Откатить всё</button>
    {:else if !edits.length}
      <p role="status">Нет несохранённых изменений</p>
    {/if}
  </Dialog>
{:else if error}
  <div class="line error" role="alert">{error}<button onclick={() => retry++}>Повторить</button></div>
{:else}
  <p role="status">Загружаем ответы…</p>
{/if}

<style>
  h1 {
    font-size: 1.5rem;
    margin-bottom: 0.25rem;
  }
  h2 {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.75rem;
    font-size: 1.125rem;
  }
  h2 span {
    font-size: 0.875rem;
    color: var(--warning);
    font-weight: 550;
  }
  article {
    display: grid;
    grid-template-columns: minmax(0, 1fr) 9rem;
    gap: 1.5rem;
    align-items: start;
    border-top: 1px solid var(--border);
    padding-block: 1.25rem;
    overflow-wrap: anywhere;
  }
  article .stack {
    grid-template-columns: minmax(0, 1fr);
    gap: 0.75rem;
  }
  .conflict {
    color: var(--warning);
    display: grid;
    gap: 0.5rem;
    max-height: 50dvh;
    overflow: auto;
  }
  .differences {
    max-height: 6rem;
    overflow: auto;
    font-size: 0.875rem;
  }
  .comparison {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(17rem, 100%), 1fr));
    gap: 0.75rem;
  }
  section {
    min-width: 0;
    background: var(--editor-surface);
    border-radius: var(--radius-large);
    padding: 0.875rem;
  }
  h3 {
    margin-bottom: 0.5rem;
    color: var(--muted);
    font-size: 0.875rem;
  }
  .bar {
    position: sticky;
    bottom: 0;
    z-index: 1;
    container: builder / inline-size;
    margin-bottom: calc(-1 * var(--page-padding));
    background: var(--surface);
  }
  .conflict {
    border-top: 1px solid var(--border);
    padding-block: 0.75rem;
  }
  .change {
    gap: 0.375rem;
    padding-block: 0.625rem;
    border-bottom: 1px solid var(--border);
  }
  .automatic {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.375rem 0.75rem;
  }
  .changed input {
    border-color: var(--primary);
  }
  input:invalid {
    scroll-margin-bottom: 12rem;
    border-color: var(--danger);
  }
  .totals {
    font-size: 0.875rem;
    gap: 0.625rem;
    justify-content: center;
  }
  .totals button,
  .change button {
    font-size: inherit;
    min-height: 2.5rem;
    padding-inline: 0.75rem;
  }
  input {
    scroll-margin-block: 7rem;
  }
  button {
    min-height: 2.625rem;
  }
  @container (width<38rem) {
    article {
      grid-template-columns: minmax(0, 1fr);
      gap: 0.75rem;
    }
    label {
      grid-template-columns: auto 7rem;
      align-items: center;
      justify-content: start;
    }
    .spread {
      gap: 0.5rem;
    }
    .totals,
    .change {
      font-size: 0.8125rem;
      gap: 0.25rem;
    }
    .totals button,
    .change button {
      padding-inline: 0.5rem;
    }
    label small {
      grid-column: 1/-1;
    }
    h1 {
      font-size: 1.25rem;
    }
  }
</style>
