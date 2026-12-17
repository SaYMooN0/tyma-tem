<script lang="ts">
  import { ApiResultsService, type StudentResult } from "$lib/ts/backend/results";
  import { LiveList } from "$lib/ts/live-list.svelte";
  import type { Session } from "$lib/ts/backend/sessions";
  import type { Attempt } from "$lib/ts/backend/test-taking";
  import { localTime } from "$lib/api";
  import { CheckmarkCircle02Icon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import { points } from "./review";
  let {
    session,
    work,
    token,
    closed,
    managed,
    remaining,
    canStart
  }: {
    session: Session;
    work?: Attempt;
    token: string;
    closed: boolean;
    managed: boolean;
    remaining?: number | null;
    canStart?: boolean;
  } = $props();

  const history = new LiveList<StudentResult>((signal) => ApiResultsService.history(fetch, token, signal), 8000);
  $effect(() => history.start());
  const row = $derived(history.items?.find((r) => r.sessionId === session.sessionId));
  const result = $derived(work ? row?.attempts.find((a) => a.attemptId === work?.attemptId) : row);
  const visibility = $derived(session.resultVisibility);
</script>

<section class="stack">
  <div class="accepted">
    <Icon data={CheckmarkCircle02Icon} size={32} />
    <div>
      <h2>{work ? "Работа принята" : "Попытки закончились"}</h2>
      {#if work}
        <p>Попытка №{work.attemptNumber} · {localTime(work.finishedAt)}</p>
        <p>Отвечено на {work.answeredCount} из {work.questionCount}</p>
      {/if}
    </div>
  </div>
  <div role="status">
    {#if row?.resultsVisible && result?.grade}
      <h3>{work ? "Проверено" : "Итог"} · {points(result.grade)}</h3>
      {#if work && row.selectedAttemptId === work.attemptId}<p>Эта попытка идёт в зачёт.</p>{/if}
    {:else if visibility?.mode === "VisibleAfterDate" && visibility.at && !row?.resultsVisible && Date.parse(visibility.at) > Date.now()}
      <h3>Баллы откроются {localTime(visibility.at)}</h3>
    {:else if visibility?.mode === "Hidden" || row?.resultsVisible === false}
      <h3>Баллы скрыты преподавателем</h3>
    {:else if result?.status === "Pending"}
      <h3>На проверке</h3>
      <p>Баллы появятся в разделе «Результаты», когда проверка завершится.</p>
    {:else}
      <h3>Обрабатываем результат</h3>
      <p>Проверить статус можно позже в разделе «Результаты».</p>
    {/if}
    {#if history.error}<p class="error">{history.error} Повторим запрос автоматически.</p>{/if}
  </div>
  <div class="line">
    {#if work}<a class="button primary" href={"/history?session=" + session.sessionId + "&attempt=" + work.attemptId}
        >Ответы и результат</a
      >{/if}
    <a class="button" href={"/history?session=" + session.sessionId}>История попыток</a>
  </div>
  <p class="retry">
    {#if closed}Сессия завершена. Новых попыток нет.
    {:else if remaining === 0}Лимит попыток исчерпан.
    {:else if managed}Следующую попытку может запустить преподаватель.
    {:else if canStart}{remaining == null ? "Число попыток не ограничено." : "Осталось попыток · " + remaining}
    {:else}Новая попытка пока недоступна.{/if}
  </p>
</section>

<style>
  section {
    max-width: 42rem;
    grid-template-columns: minmax(0, 1fr);
  }
  .accepted {
    display: flex;
    align-items: start;
    gap: 0.75rem;
    background: color-mix(in srgb, var(--success) 7%, white);
    color: var(--success);
    padding: 1.125rem;
    border-radius: var(--radius-large);
  }
  .accepted :global(svg) {
    flex: none;
  }
  p {
    margin-top: 0.375rem;
    color: var(--muted);
  }
  .line {
    gap: 0.5rem;
  }
  a {
    min-height: 2.75rem;
  }
  .retry {
    padding-top: 1rem;
    border-top: 1px solid var(--border);
    color: var(--text);
    font-weight: 550;
  }
  @media (width<34rem) {
    a {
      flex: 1;
      text-align: center;
    }
    .accepted {
      padding: 0.875rem;
    }
  }
</style>
