<script lang="ts">
  import { beforeNavigate } from "$app/navigation";
  import { changeQuery } from "$lib/ts/navigation";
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
    name,
    studentId = $bindable(),
    saved
  }: {
    token: string;
    sessionId: string;
    attemptId: string;
    queue: string[];
    name: string;
    studentId: string;
    saved: (next: string | null) => Promise<void>;
  } = $props();
  let work = $state.raw<Grading>();
  let scores = $state<Record<string, number | undefined>>({});
  let saving = $state(false);
  let error = $state("");
  let notice = $state("");
  let journal = $state(false);
  let retry = $state(0);
  const next = $derived(nextWork(queue, attemptId));
  const questions = $derived(work?.questions ?? []);
  const unsaved = $derived(questions.some((q) => scores[q.questionId] !== (q.score ?? undefined)));
  const missing = $derived(questions.filter((q) => scores[q.questionId] == null));
  const total = $derived(
    points({
      score: questions.reduce((sum, q) => sum + (scores[q.questionId] ?? 0), 0),
      maxScore: questions.reduce((sum, q) => sum + q.maxScore, 0)
    })
  );
  let conflicts = $state<string[]>([]);
  let pendingRead: AbortController | undefined;
  let disposed = false;

  function apply(response: Grading, refresh = false) {
    if (response.attemptId !== attemptId || response.sessionId !== sessionId) {
      error = "Полученные данные не относятся к выбранной попытке.";
      return false;
    }
    const updated = Object.fromEntries(response.questions.map((q) => [q.questionId, q.score ?? undefined]));
    const disagreements: string[] = [];
    if (refresh && work) {
      if (response.revision <= work.revision) return false;
      for (const q of work.questions) {
        const id = q.questionId;
        const local = scores[id];
        const prior = q.score ?? undefined;
        if (local === prior || local === updated[id]) continue;
        if (prior !== updated[id] || conflicts.includes(id)) disagreements.push(id);
        updated[id] = local;
      }
      notice = "Баллы обновлены в другой вкладке";
    }
    work = response;
    studentId = response.studentId;
    scores = updated;
    conflicts = disagreements;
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
      error = "";
      apply(response, true);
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
  beforeNavigate(({ cancel, willUnload }) => {
    if (unsaved && (willUnload || saving || !confirm("Выйти без сохранения баллов?"))) cancel();
  });
  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (saving || !work || !unsaved || conflicts.length) return;
    const target = event.submitter?.id === "save-next" && !missing.length ? next : null;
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
          if (!conflicts.length && !error) notice = "Баллы обновлены. Проверьте и сохраните оставшиеся изменения.";
        } else error = failureText(response);
        return;
      }
      if (!apply(response)) return;
      notice = "Баллы сохранены";
      await saved(response.grade ? (target ?? null) : null);
    } finally {
      saving = false;
    }
  }
</script>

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
    {#if missing.length}<button onclick={() => document.getElementById(missing[0].questionId)?.focus()}
        >Без баллов · {missing.length}</button
      >{/if}
  </div>
  {#if journal}<Journal {token} {sessionId} {attemptId} questions={questions.map((q) => q.questionId)} />{/if}
  <form
    onsubmit={submit}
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
            {#if question.rule.mode === "Manual"}<span>Ручная проверка</span>{/if}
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
        <label
          >Баллы из {question.maxScore}
          <input
            {id}
            type="number"
            min="0"
            max={question.maxScore}
            disabled={saving}
            inputmode="decimal"
            step="any"
            required={question.score != null}
            placeholder="—"
            bind:value={scores[id]}
          />
        </label>
      </article>
    {/each}
    <footer>
      {#if error}<p class="error" role="alert">{error} Введённые баллы сохранены в форме.</p>{/if}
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
        <div class="spread">
          <div class="line">
            <strong class="numeric">{total}</strong>
            <small role="status"
              >{saving
                ? "Сохранение…"
                : unsaved
                  ? "Есть изменения"
                  : notice || (missing.length ? "Без баллов · " + missing.length : "Проверено")}</small
            >
          </div>
          <div class="line">
            <button type="submit" class:primary={!next || !!missing.length} disabled={saving || !unsaved}
              >Сохранить баллы</button
            >
            {#if next}
              {#if unsaved}
                <button type="submit" class="primary" id="save-next" disabled={saving || !!missing.length}
                  >Сохранить и дальше</button
                >
              {:else}
                <button type="button" disabled={saving} onclick={() => saved(next ?? null)}>Следующая работа</button>
              {/if}
            {/if}
          </div>
        </div>
      {/if}
    </footer>
  </form>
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
  footer {
    position: sticky;
    bottom: 0;
    z-index: 1;
    padding-block: 0.75rem max(0.75rem, env(safe-area-inset-bottom));
    border-top: 1px solid var(--border);
    background: var(--surface);
  }
  footer .line {
    gap: 0.5rem;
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
    footer .line:last-child {
      width: 100%;
      flex-wrap: nowrap;
    }
    footer button {
      flex: auto;
      padding-inline: 0.5rem;
    }
    h1 {
      font-size: 1.25rem;
    }
  }
</style>
