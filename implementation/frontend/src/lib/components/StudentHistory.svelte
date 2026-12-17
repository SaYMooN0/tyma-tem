<script lang="ts">
  import { LiveList } from "$lib/ts/live-list.svelte";
  import { page } from "$app/state";
  import { changeQuery } from "$lib/ts/navigation";
  import StatusLabel from "./StatusLabel.svelte";
  import { localTime } from "$lib/api";
  import { failureText } from "$lib/ts/backend-result";
  import { ApiResultsService as results, type StudentResult } from "$lib/ts/backend/results";
  import { ApiTestTakingService as taking, type Attempt } from "$lib/ts/backend/test-taking";
  import { ArrowLeft02Icon, ArrowRight02Icon } from "$lib/icons/ui";
  import Icon from "./Icon.svelte";
  import AttemptReview from "./history/AttemptReview.svelte";
  import { historyRows, points, resultTitle, sessionLabel, statuses } from "./history/review";

  let { token }: { token: string } = $props();
  const history = new LiveList<StudentResult>((signal) => results.history(fetch, token, signal), 8000);
  const selectedSession = $derived(page.url.searchParams.get("session"));
  const attemptId = $derived(page.url.searchParams.get("attempt"));
  const query = $derived(page.url.searchParams.get("q") ?? "");
  const rows = $derived(history.items && historyRows(history.items, selectedSession, query));
  const listUrl = $derived.by(() => {
    const params = new URLSearchParams(page.url.search);
    params.delete("attempt");
    return "/history" + (params.size ? "?" + params : "");
  });
  let returnTo: { id: string; top: number; list: string } | undefined;
  let details = $state.raw<Attempt>();
  let detailsError = $state("");
  let detailsController: AbortController | undefined;

  const summary = $derived(history.items?.find((row) => row.sessionId === details?.sessionId));

  async function loadDetails(id: string) {
    detailsController?.abort();
    detailsController = new AbortController();
    const { signal } = detailsController;

    detailsError = "";
    const result = await taking.attempt(
      fetch,
      token,
      encodeURIComponent(id),
      AbortSignal.any([signal, AbortSignal.timeout(15000)])
    );
    if (signal.aborted) return;

    if (!result.isOk) detailsError = failureText(result);
    else if (!result.finishedAt) detailsError = "Разбор откроется после завершения попытки.";
    else if (result.attemptId !== id) detailsError = "Сервер вернул другую попытку.";
    else details = result;
  }

  $effect(() => {
    details = undefined;
    if (attemptId) {
      const id = attemptId;
      // Правильные ответы могут открыться по времени независимо от баллов.
      const refresh = () => {
        if (!document.hidden) void loadDetails(id);
      };
      const timer = window.setInterval(refresh, 60000);
      window.addEventListener("online", refresh);
      document.addEventListener("visibilitychange", refresh);
      refresh();
      return () => {
        window.removeEventListener("online", refresh);
        document.removeEventListener("visibilitychange", refresh);
        clearInterval(timer);
        detailsController?.abort();
      };
    }

    if (!returnTo) window.scrollTo(0, 0);
    if (returnTo?.list === listUrl) {
      const { id, top } = returnTo;
      returnTo = undefined;
      const frame = requestAnimationFrame(() => {
        const link = document.getElementById(id);
        window.scrollTo(0, top);
        link?.focus({ preventScroll: true });
        link?.scrollIntoView({ block: "nearest" });
      });
      return () => cancelAnimationFrame(frame);
    }
  });
  $effect(() => history.start());
</script>

<section class="stack">
  <header class="spread">
    {#if attemptId}
      <a class="back" href={listUrl} data-sveltekit-replacestate>
        <Icon data={ArrowLeft02Icon} />К списку результатов
      </a>
    {:else}
      <h1>Результаты</h1>
    {/if}
    {#if !attemptId && !selectedSession}
      <input
        type="search"
        aria-label="Поиск результатов"
        placeholder="Сессия или тест"
        value={query}
        oninput={(event) => void changeQuery("q", event.currentTarget.value)}
      />
    {/if}
  </header>
  {#if history.error}<p class="error" role="alert">
      {history.error} <button onclick={() => history.refresh()}>Повторить</button>
    </p>{/if}
  {#if attemptId}
    {#if detailsError}<p class="error" role="alert">
        {detailsError} <button onclick={() => loadDetails(attemptId!)}>Повторить</button>
      </p>{/if}
    {#if details && details.attemptId === attemptId}
      {#key details.attemptId}
        <AttemptReview {details} {summary} {token} />
      {/key}
    {:else if !detailsError}
      <p role="status">Загрузка ответов…</p>
    {/if}
  {:else if rows}
    {#if selectedSession}<a href="/history">Показать все сессии</a>{/if}
    {#if rows.length}
      <div class="list">
        <div class="labels" aria-hidden="true">
          <span>Тест и сессия</span><span>Попытка</span><span>Дата сдачи</span><span>Статус</span><span>Баллы</span
          ><span></span>
        </div>
        {#each rows as row (row.sessionId)}
          <section class="session" aria-labelledby={row.sessionId}>
            <div class="name">
              <h2 id={row.sessionId}>{resultTitle(row)}</h2>
              {#if sessionLabel(row)}<p class="quiet">{sessionLabel(row)}</p>{/if}
              {#if row.attempts.length}
                {#if !row.resultsVisible}
                  <p class="quiet">Баллы скрыты</p>
                {:else if row.grade}
                  <p class="total numeric">Итог · {points(row.grade)}</p>
                  {#if row.attempts.length > 1}<small
                      >{row.overridden ? "Попытку выбрал преподаватель" : "Лучшая из проверенных попыток"}</small
                    >{/if}
                {:else}
                  <p class="quiet">Итог появится после проверки</p>
                {/if}
              {/if}
            </div>
            <div class="attempts">
              {#each row.attempts as attempt (attempt.attemptId)}
                {@const selected = row.resultsVisible && row.selectedAttemptId === attempt.attemptId}
                <div class="attempt" class:selected>
                  <div>
                    № {attempt.attemptNumber ?? "—"}
                    {#if selected}<strong class="credit">В зачёте</strong>{/if}
                  </div>
                  <time class="numeric" datetime={attempt.finishedAt ?? undefined}>{localTime(attempt.finishedAt)}</time
                  >
                  <StatusLabel
                    tone={!row.resultsVisible ? "neutral" : attempt.status === "Graded" ? "complete" : "pending"}
                    >{row.resultsVisible ? (statuses[attempt.status] ?? attempt.status) : "Сдано"}</StatusLabel
                  >
                  <strong class="numeric">{row.resultsVisible && attempt.grade ? points(attempt.grade) : "—"}</strong>
                  {#if attempt.finishedAt}
                    <a
                      class="button"
                      id={attempt.attemptId}
                      href={listUrl + (listUrl.includes("?") ? "&" : "?") + "attempt=" + attempt.attemptId}
                      aria-label={"Открыть ответы · " + resultTitle(row) + " · Попытка №" + attempt.attemptNumber}
                      onclick={() => (returnTo = { id: attempt.attemptId, top: window.scrollY, list: listUrl })}
                      >Ответы <Icon data={ArrowRight02Icon} size={16} /></a
                    >
                  {/if}
                </div>
              {:else}
                <p class="empty quiet">{statuses[row.status] ?? row.status}</p>
              {/each}
            </div>
          </section>
        {/each}
      </div>
    {:else}<p class="quiet">{query ? "По этому запросу результатов нет." : "Результатов пока нет."}</p>{/if}
  {:else if !history.error}<p role="status">Загрузка результатов…</p>{/if}
</section>

<style>
  .stack {
    container-type: inline-size;
    grid-template-columns: minmax(0, 1fr);
    gap: clamp(1rem, 3vw, 1.5rem);
  }
  .back {
    display: inline-flex;
    gap: 0.5rem;
    align-items: center;
    min-height: 2.5rem;
    font-weight: 550;
    text-decoration: none;
  }
  .back:hover {
    text-decoration: underline;
  }
  button,
  .button {
    min-height: 2.5rem;
  }
  .list {
    --columns: minmax(5rem, 0.7fr) minmax(10.5rem, 1.4fr) minmax(7rem, 1fr) minmax(5.5rem, 0.8fr) 7rem;
    --title: minmax(0, 3.2fr);
    overflow-wrap: anywhere;
  }
  .labels,
  .session,
  .attempts,
  .attempt {
    display: grid;
    grid-template-columns: var(--title) var(--columns);
    align-items: center;
    column-gap: 1rem;
    border-bottom: 1px solid var(--border);
  }
  .labels {
    padding-block: 0.75rem;
    color: var(--muted);
    font-size: 0.875rem;
    font-weight: 550;
  }
  .name {
    padding: 1.25rem 0;
  }
  h2 {
    font-size: 1.125rem;
  }
  .name p {
    margin-top: 0.25rem;
  }
  .name .total {
    margin-top: 0.625rem;
    font-weight: 650;
  }
  .attempts,
  .attempt {
    grid-template-columns: subgrid;
    border: 0;
    grid-column: 2 / -1;
  }
  .attempt {
    grid-column: 1 / -1;
    min-height: 5rem;
    padding-block: 0.75rem;
  }
  .attempt + .attempt {
    border-top: 1px solid var(--border);
  }
  .attempt:focus-within,
  .attempt:hover {
    background: var(--editor-surface);
  }
  .empty {
    grid-column: 3 / -1;
  }
  time {
    font-size: 0.9375rem;
  }
  .credit {
    display: block;
    font-size: 0.8125rem;
    color: var(--primary);
  }
  input[type="search"] {
    width: min(20rem, 100%);
  }
  .selected {
    background: var(--editor-surface);
  }
  .total {
    color: var(--success);
  }
  @media (prefers-reduced-motion: no-preference) {
    .attempt,
    .button {
      transition: background-color var(--motion-color);
    }
  }
  @container (width < 61rem) {
    .labels {
      display: none;
    }
    .session {
      display: block;
      padding-block: 1rem;
    }
    .name {
      padding: 0;
    }
    .attempts {
      display: block;
    }
    .attempt {
      grid-template-columns: minmax(4rem, 0.6fr) minmax(10.5rem, 1.6fr) minmax(7rem, 1fr) minmax(5rem, 0.8fr) auto;
      gap: 0.75rem;
    }
    .button {
      margin-left: auto;
    }
  }

  @container (width < 42rem) {
    h1 {
      font-size: 1.5rem;
    }
    .back {
      font-size: 0.875rem;
      gap: 0.25rem;
    }
    button {
      padding-inline: 0.625rem;
    }
    .session {
      padding-bottom: 0.5rem;
    }
    .attempt {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto auto;
      gap: 0.5rem;
    }
    .attempt > div {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.25rem 0.5rem;
      font-weight: 550;
    }
    time {
      grid-column: 2 / -1;
      justify-self: end;
      color: var(--muted);
      font-size: 0.875rem;
    }

    .button {
      white-space: nowrap;
      padding-inline: 0.75rem;
    }
    .empty {
      margin-block: 0.5rem;
    }
  }
</style>
