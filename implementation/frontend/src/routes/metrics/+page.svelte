<script lang="ts">
  import { invalidate } from "$app/navigation";
  import type { PageProps } from "./$types";
  import Icon from "$lib/components/Icon.svelte";
  import Segmented from "$lib/components/Segmented.svelte";
  import { ReloadIcon } from "$lib/icons/ui";
  import { duration, percentage, summarize, type SubmissionMetric, type TestMetric } from "$lib/ts/metrics";
  import MetricRow from "./MetricRow.svelte";

  let { data }: PageProps = $props();
  let tests = $derived(data.tests);
  let sessions = $derived(data.sessions);
  let dataset = $state("runs");
  let days = $state(0);
  let refreshing = $state(false);
  let expanded = $state(true);
  const start = $derived(days ? data.asOf - days * 86400000 : -Infinity);
  const report = $derived(summarize(tests, sessions, dataset === "pilot", start, data.asOf));
  const dateFormat = new Intl.DateTimeFormat("ru", { dateStyle: "short", timeStyle: "short" });

  async function refresh() {
    refreshing = true;
    try {
      await invalidate("metrics:data");
    } finally {
      refreshing = false;
    }
  }
  function saved(value: TestMetric | SubmissionMetric) {
    if ("testVersionId" in value)
      tests = tests.map((test) => (test.testVersionId === value.testVersionId ? value : test));
    else sessions = sessions.map((session) => (session.sessionId === value.sessionId ? value : session));
  }
</script>

<svelte:head><title>Продуктовые метрики · Тьма Тем</title></svelte:head>
<div class="metrics">
  <header>
    <h1>Продуктовые метрики</h1>
    <button onclick={refresh} disabled={refreshing} aria-label={refreshing ? "Обновляем…" : "Обновить"}>
      <Icon data={ReloadIcon} /><span>{refreshing ? "Обновляем…" : "Обновить"}</span>
    </button>
  </header>
  <div class="filters">
    <Segmented
      label="Выборка"
      options={[
        { value: "runs", label: "Прогоны" },
        { value: "pilot", label: "Пилот" }
      ]}
      bind:value={dataset}
    />
    <select aria-label="Период" bind:value={days}>
      <option value={0}>За всё время</option>
      <option value={7}>За 7 дней</option>
      <option value={30}>За 30 дней</option>
      <option value={90}>За 90 дней</option>
    </select>
    <small>Мои тесты и сессии · {days ? dateFormat.format(start) + " — " : "по "}{dateFormat.format(data.asOf)}</small>
  </div>

  <div class="cards" aria-live="polite">
    <article>
      <h2><span>№ 1</span> Подготовка теста</h2>
      <strong>{duration(report.median)}</strong>
      <p>Тестов с назначением группе — {report.assigned}</p>
      <small>Медиана от создания черновика до первого назначения группе. Период по дате назначения.</small>
      {#if report.change !== null}
        <p class="comparison">
          <b>{report.change > 0 ? "+" : ""}{percentage(report.change)}</b> · пар для сравнения — {report.pairs}<br />
          Было {duration(report.baseline)}, стало {duration(report.comparison)}
        </p>
      {:else if report.assigned}
        <a href="#sample" onclick={() => (expanded = true)}>Добавить ручной замер</a>
      {/if}
      <footer>Цель через 3 месяца <b>−30 %</b></footer>
    </article>
    <article>
      <h2><span>№ 4</span> Использование банка</h2>
      <strong>{percentage(report.reuse.percent)}</strong>
      <p>Из банка {report.reuse.numerator} из {report.reuse.denominator} вопросов</p>
      <small
        >Первых публикаций за период — {report.published}. Считаем оставшиеся в них вопросы. Удалённые вопросы и
        повторные публикации исключены.</small
      >
      <footer>Цель через 3 месяца <b>≥ 25 %</b></footer>
    </article>
    <article>
      <h2><span>№ 13</span> Успешная сдача</h2>
      <strong>{percentage(report.submissions.percent)}</strong>
      <p>Сдали {report.submissions.numerator} из {report.submissions.denominator} начавших</p>
      <small
        >Закрытых сессий за период — {report.closed}. Каждая пара «студент — сессия» учитывается один раз. Достаточно
        одной принятой в срок работы, включая автосдачу и архив. Отменённые сессии исключены.</small
      >
      <footer>Цель через 3 месяца <b>≥ 95 %</b></footer>
    </article>
  </div>

  <section id="sample">
    <h2>Выборка и ручные замеры</h2>
    <p class="quiet">
      Ниже все ваши данные за всё время. Новые тесты и сессии относятся к прогонам. Отметьте реальные занятия и тесты
      отдельно для пилота. Синтетические прогоны оставьте без отметки.
    </p>
    {#if tests.length}
      <p class="quiet">
        Укажите время подготовки сопоставимого теста в прежнем инструменте. Сравниваем медианы только по тестам с обоими
        замерами, без округления исходных данных. Чтобы убрать замер, очистите поле и сохраните.
      </p>
      <details bind:open={expanded}>
        <summary>Первые публикации · {tests.length}</summary>
        {#each tests as test (test.testVersionId)}
          <MetricRow item={test} token={data.account.token} {saved} />
        {/each}
      </details>
    {:else}
      <p class="empty">
        После первой публикации здесь появится тест для ручного замера. Для расчёта времени назначьте его группе.
      </p>
    {/if}
    {#if sessions.length}
      <details>
        <summary>Закрытые сессии · {sessions.length}</summary>
        {#each sessions as session (session.sessionId)}
          <MetricRow item={session} token={data.account.token} {saved} />
        {/each}
      </details>
    {/if}
  </section>
</div>

<style>
  .metrics {
    display: grid;
    gap: 1.25rem;
    margin-inline: auto;
    width: min(100%, 76rem);
    container-type: inline-size;
  }
  header,
  .filters,
  footer,
  h2 {
    display: flex;
    align-items: center;
    gap: 0.75rem;
    flex-wrap: wrap;
  }
  header,
  footer {
    justify-content: space-between;
  }
  .filters select {
    width: auto;
  }
  .filters small {
    margin-left: auto;
  }
  .cards {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 1rem;
  }
  article {
    display: flex;
    flex-direction: column;
    gap: 0.625rem;
    padding: 1.25rem;
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
  }
  article h2 {
    font-size: 1.0625rem;
    gap: 0.5rem;
  }
  h2 span {
    font-size: 0.8125rem;
    color: var(--primary);
    white-space: nowrap;
  }
  article strong {
    font-variant-numeric: tabular-nums;
    color: var(--primary);
    font-size: 1.875rem;
    letter-spacing: -0.035em;
    line-height: 1.2;
    margin-top: 0.375rem;
  }
  article :is(a, .comparison, footer),
  .empty {
    font-size: 0.875rem;
  }
  article :is(small, a, .comparison):last-of-type {
    margin-bottom: 0.375rem;
  }
  footer {
    margin-top: auto;
    border-top: 1px solid var(--border);
    color: var(--muted);
    padding-top: 0.875rem;
    gap: 0.25rem;
  }
  footer b {
    color: var(--text);
  }
  section {
    display: grid;
    gap: 0.625rem;
    margin-top: 0.5rem;
    scroll-margin-top: 1rem;
  }
  section .quiet {
    max-width: 88ch;
  }
  .empty {
    padding: 1rem;
    background: var(--editor-surface);
    border-radius: var(--radius-large);
  }
  summary {
    cursor: pointer;
    padding-block: 0.625rem;
    color: var(--primary);
    font-weight: 600;
  }
  @container (width < 55rem) {
    .cards {
      grid-template-columns: 1fr;
    }
    article {
      padding: 1rem;
    }
    .filters small {
      margin-left: 0;
    }
  }
  @container (width < 32rem) {
    h1 {
      font-size: 1.375rem;
    }
    .filters select {
      flex: 1 1 9rem;
    }
    header button span {
      display: none;
    }
    header button {
      padding-inline: 0.625rem;
    }
    .cards {
      gap: 0.75rem;
    }
  }
</style>
