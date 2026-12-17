<script lang="ts">
  import type { StudentResult } from "$lib/ts/backend/results";
  import type { Attempt } from "$lib/ts/backend/test-taking";
  import { localTime } from "$lib/api";
  import { ArrowLeft02Icon, ArrowRight02Icon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import ContentReader from "../content/ContentReader.svelte";
  import ReviewAnswer from "./ReviewAnswer.svelte";
  import { outcomes, points, resultTitle, reviewQuestions, sessionLabel, statuses, type Outcome } from "./review";

  let { details, summary, token }: { details: Attempt; summary?: StudentResult; token: string } = $props();
  const attempt = $derived(summary?.attempts.find((a) => a.attemptId === details.attemptId));
  const visible = $derived(summary?.resultsVisible === true);
  const review = $derived(reviewQuestions(details.questions, visible, attempt));
  const unknownLabel = $derived(attempt?.status === "Pending" ? "Оценка уточняется" : "Нет разбивки");
  const labels = $derived({
    all: "Все вопросы",
    correct: "Верно",
    wrong: "Ошибки",
    partial: "Частично верно",
    skipped: "Пропуски",
    manual: "Ручная проверка",
    unknown: unknownLabel
  });
  type Filter = Outcome | "all";
  let filter = $state<Filter>("all");
  let questionId = $state("");
  const filters = $derived(
    (Object.keys(labels) as Filter[])
      .map((id) => ({
        id,
        count: id === "all" ? review.length : review.filter((q) => q.status === id).length
      }))
      .filter((f) => f.count && (f.id !== "unknown" || visible))
  );
  const active = $derived(filters.some((f) => f.id === filter) ? filter : "all");
  const questions = $derived(active === "all" ? review : review.filter((q) => q.status === active));
  const index = $derived(
    Math.max(
      0,
      questions.findIndex((q) => q.question.questionId === questionId)
    )
  );
  const current = $derived(questions[index]);
  const attemptId = $derived(details.attemptId);
</script>

<div class="overview">
  <div>
    <h1>{summary ? resultTitle(summary) : "Разбор ответов"}</h1>
    <div class="line meta">
      {#if summary && sessionLabel(summary)}<span>{sessionLabel(summary)}</span>{/if}
      <span>Попытка №{details.attemptNumber}</span>
      {#if !visible || !attempt?.grade}<span>Отвечено {details.answeredCount} из {details.questionCount}</span>{/if}
      <time datetime={details.finishedAt ?? undefined}>{localTime(details.finishedAt)}</time>
      {#if attempt}<strong>{visible ? (statuses[attempt.status] ?? attempt.status) : "Сдано"}</strong>{/if}
    </div>
  </div>
  <div class="score" role="status">
    {#if !summary || !attempt}
      Уточняем результат
    {:else if !visible}
      Итог скрыт
    {:else if attempt.grade}
      <span class="quiet">{summary.selectedAttemptId === attemptId ? "Итоговые баллы" : "Баллы за попытку"}</span>
      <strong class="numeric">{points(attempt.grade)}</strong>
    {:else}
      Баллы появятся после проверки
    {/if}
  </div>
</div>

{#if details.questions.length < details.questionCount}
  <p class="quiet">Доступно для разбора {details.questions.length} из {details.questionCount}</p>
{/if}
{#if current}
  <div class="filters" role="group" aria-label="Отбор вопросов">
    {#each filters as { id, count } (id)}
      <button
        aria-pressed={active === id}
        onclick={() => {
          filter = id;
          questionId = "";
        }}
      >
        {labels[id]} <span class="numeric">{count}</span>
      </button>
    {/each}
  </div>
  {@const q = current.question}
  <div class="spread">
    <div class="line">
      <select
        aria-label="Перейти к вопросу"
        value={q.questionId}
        onchange={(event) => (questionId = event.currentTarget.value)}
      >
        {#each questions as item (item.question.questionId)}
          <option value={item.question.questionId}>Вопрос {item.question.position + 1}</option>
        {/each}
      </select>
      <span role="status" class={current.status}>
        {current.status === "unknown" ? (visible ? unknownLabel : "Ответ дан") : outcomes[current.status]}
        {#if typeof current.score === "number"}
          · {points({ score: current.score, maxScore: q.maxScore })}
        {/if}
      </span>
    </div>
    <div class="line">
      <button disabled={index === 0} onclick={() => (questionId = questions[index - 1].question.questionId)}>
        <Icon data={ArrowLeft02Icon} size={16} />Назад
      </button>
      <span class="quiet numeric">{index + 1} из {questions.length}</span>
      <button
        disabled={index === questions.length - 1}
        onclick={() => (questionId = questions[index + 1].question.questionId)}
      >
        Далее<Icon data={ArrowRight02Icon} size={16} />
      </button>
    </div>
  </div>
  {#key q}
    <article>
      <div class="prompt"><ContentReader value={q} {token} {attemptId} /></div>
      <div class="compare">
        <section>
          <h2>Ваш ответ</h2>
          <ReviewAnswer answer={q.answer} presentation={q.answerPresentation} {token} {attemptId} />
        </section>
        {#if q.expectedAnswer != null}
          <section>
            <h2>Эталон</h2>
            <ReviewAnswer answer={q.expectedAnswer} presentation={q.answerPresentation} {token} {attemptId} />
          </section>
        {/if}
      </div>
      {#if q.explanation}
        <section class="note">
          <h2>Комментарий к вопросу</h2>
          <p class="question-text">{q.explanation}</p>
        </section>
      {/if}
    </article>
  {/key}
{:else}
  <p class="quiet">Вопросы сейчас недоступны</p>
{/if}

<style>
  .overview {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    align-items: center;
    gap: 1.5rem;
  }
  .meta {
    margin-top: 0.625rem;
    color: var(--muted);
    overflow-wrap: anywhere;
  }
  .meta span,
  .meta time {
    border-right: 1px solid var(--border);
    padding-right: 0.75rem;
  }
  .score {
    display: grid;
    text-align: right;
    color: var(--muted);
    font-weight: 550;
  }
  .score strong {
    color: var(--text);
    font-size: 1.875rem;
    line-height: 1.25;
  }
  .filters {
    display: flex;
    flex-wrap: wrap;
    column-gap: 1.5rem;
    border-bottom: 1px solid var(--border);
  }
  button {
    min-height: 2.5rem;
  }
  .filters button {
    padding: 0.625rem 0;
    border: 0;
    border-bottom: 0.1875rem solid transparent;
    border-radius: 0;
    background: transparent;
    color: var(--muted);
    font-size: 1rem;
    font-weight: 550;
  }
  .filters button:hover {
    background: var(--primary-tint);
  }
  .filters button[aria-pressed="true"] {
    color: var(--primary);
    border-color: var(--primary);
    background: transparent;
  }
  select {
    width: auto;
    font-weight: 600;
  }
  span[role="status"] {
    font-weight: 600;
    color: var(--muted);
  }
  span.correct {
    color: var(--success);
  }
  span.wrong {
    color: var(--danger);
  }
  span.partial,
  span.manual {
    color: var(--warning);
  }
  article {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 1.5rem;
    overflow-wrap: anywhere;
  }
  .prompt {
    font-size: 1.375rem;
    font-weight: 550;
    max-width: 62rem;
  }
  .compare {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(22rem, 100%), 1fr));
    gap: 1.5rem;
    align-items: start;
  }
  section {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.75rem;
    min-width: 0;
    max-width: 56rem;
  }
  .compare section {
    padding-top: 1rem;
    border-top: 1px solid var(--border);
  }
  h2 {
    font-size: 1rem;
    color: var(--muted);
  }
  .note {
    gap: 0.375rem;
    border-left: 0.1875rem solid var(--primary-border);
    padding-left: 1rem;
  }

  @container (width < 37rem) {
    .overview {
      grid-template-columns: minmax(0, 1fr);
      gap: 0.75rem;
    }
    h1 {
      font-size: 1.375rem;
    }
    .meta {
      font-size: 0.875rem;
      gap: 0.25rem 0.75rem;
      margin-top: 0.5rem;
    }
    .meta span,
    .meta time {
      border: 0;
      padding: 0;
    }
    .score {
      display: flex;
      align-items: baseline;
      flex-wrap: wrap;
      gap: 0.75rem;
      text-align: left;
    }
    .score strong {
      font-size: 1.5rem;
    }
    .filters {
      column-gap: 1rem;
    }
    .filters button {
      font-size: 0.875rem;
      gap: 0.375rem;
      padding-block: 0.5rem;
    }
    .spread .line {
      width: 100%;
      justify-content: space-between;
    }
    span[role="status"] {
      font-size: 0.875rem;
    }
    article,
    .compare {
      gap: 1rem;
    }
    .prompt {
      font-size: 1.25rem;
      line-height: 1.35;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    article {
      animation: reveal var(--motion-color);
    }
    @keyframes reveal {
      from {
        opacity: 0.6;
      }
    }
  }
</style>
