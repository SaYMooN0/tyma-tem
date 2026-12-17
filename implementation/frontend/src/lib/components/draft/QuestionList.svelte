<script lang="ts">
  import { onMount } from "svelte";
  import { Add01Icon, BookOpen01Icon, Edit02Icon, Search01Icon } from "$lib/icons/ui";
  import { questionCount } from "$lib/ts/list-view";
  import Icon from "../Icon.svelte";
  import { matches, pointsLabel, questionKinds, questionLimit } from "./questions";
  import type { Question } from "$lib/ts/backend/questions";
  let {
    questions,
    query = $bindable(),
    scrollTop = $bindable(),
    selectedId,
    select,
    create,
    importJson,
    importBank
  }: {
    questions: Question[];
    query: string;
    scrollTop: number;
    selectedId: string;
    select: (index: number) => void;
    create: () => void;
    importJson: () => void;
    importBank: () => void;
  } = $props();
  let list: HTMLDivElement;
  let search: HTMLInputElement;
  const full = $derived(questions.length >= questionLimit);
  const visible = $derived(
    questions
      .map((question, index) => ({ question, index }))
      .filter(({ question, index }) => matches(question, query, index))
  );

  onMount(() => {
    list.scrollTop = scrollTop;
    const selected = list.querySelector<HTMLButtonElement>("[aria-current]");
    selected?.focus({ preventScroll: true });
    selected?.scrollIntoView({ block: "nearest" });
  });

  function navigate(event: KeyboardEvent, index: number) {
    const target =
      event.key === "ArrowUp"
        ? index - 1
        : event.key === "ArrowDown"
          ? index + 1
          : event.key === "Home"
            ? 0
            : event.key === "End"
              ? visible.length - 1
              : -1;
    if (!visible[target]) return;
    event.preventDefault();
    list.querySelectorAll("button")[target]?.focus();
  }
  function reset() {
    query = "";
    search.focus();
  }
</script>

<nav aria-label="Вопросы теста">
  <header>
    <h2>{questionCount(questions.length)}</h2>
    <div class="search">
      <Icon data={Search01Icon} size={20} />
      <input
        type="search"
        aria-label="Найти вопрос"
        placeholder="Номер, текст, тип или категория"
        bind:this={search}
        bind:value={query}
        oninput={() => (list.scrollTop = 0)}
        onkeydown={(e) => {
          if (e.key === "Enter" && visible.length) select(visible[0].index);
          if (e.key === "Escape") reset();
          if (e.key === "ArrowDown") navigate(e, -1);
        }}
      />
    </div>
    <small role="status">{query.trim() ? "Найдено " + visible.length : full ? "Достигнут лимит" : ""}</small>
    <div class="actions">
      <button disabled={full} onclick={importJson}>Импорт JSON</button>
      <button disabled={full} onclick={importBank}><Icon data={BookOpen01Icon} />Из банка</button>
      <button class="primary" disabled={full} onclick={create}><Icon data={Add01Icon} />Новый вопрос</button>
    </div>
  </header>
  {#if visible.length}
    <div class="columns" aria-hidden="true">
      <span>№</span><span>Текст вопроса</span><span>Тип вопроса</span><span>Баллы</span>
    </div>
  {/if}
  <div class="list" bind:this={list} onscroll={() => (scrollTop = list.scrollTop)}>
    {#each visible as { question, index }, i (question.questionId)}
      <button
        class="row"
        aria-current={question.questionId === selectedId ? "true" : undefined}
        title={question.content || "Без текста"}
        onkeydown={(event) => navigate(event, i)}
        onclick={() => select(index)}
      >
        <span class="number">{index + 1}</span>
        <span class="text"
          >{#if question.category}<small>{question.category} · </small>{/if}{question.content || "Без текста"}</span
        >
        <span class="kind">{questionKinds[question.kind]}</span>
        <span class="score">{pointsLabel(question.maxPoints)}</span>
        <Icon data={Edit02Icon} size={19} />
      </button>
    {:else}
      <div class="empty">
        <p>Вопросы не найдены</p>
        <button onclick={reset}>Сбросить поиск</button>
      </div>
    {/each}
  </div>
</nav>

<style>
  nav {
    display: flex;
    flex-direction: column;
    height: 100%;
    min-width: 0;
  }
  header,
  .actions,
  .search,
  .empty {
    display: flex;
    align-items: center;
    gap: 0.5rem;
  }
  header {
    flex-wrap: wrap;
    gap: 1rem;
    padding-block: 1.5rem;
  }
  h2 {
    font-size: 1.5rem;
    margin-right: 0.5rem;
  }
  .actions {
    flex-wrap: wrap;
    margin-left: auto;
  }
  .actions button {
    min-height: 2.625rem;
  }
  .search {
    position: relative;
    width: min(22rem, 100%);
    color: var(--muted);
  }
  .search :global(svg) {
    position: absolute;
    left: 0.75rem;
    pointer-events: none;
  }
  .search input {
    padding-left: 2.5rem;
  }
  .list {
    overflow: auto;
    scrollbar-width: thin;
    scrollbar-gutter: stable;
  }
  .columns,
  button.row {
    display: grid;
    grid-template-columns: 2.5rem minmax(0, 1fr) 12rem 7rem 1.5rem;
    justify-items: start;
    gap: 1.25rem;
    width: 100%;
    padding: 1rem;
    border: 0;
    border-bottom: 1px solid var(--border);
    border-radius: 0;
    color: var(--muted);
    font-weight: 450;
    text-align: left;
  }
  .columns {
    flex: none;
    padding-block: 0.75rem;
    font-size: 0.875rem;
    font-weight: 550;
    background: var(--editor-surface);
    border-radius: var(--radius) var(--radius) 0 0;
    overflow: auto;
    scrollbar-width: thin;
    scrollbar-gutter: stable;
  }
  .number,
  .score {
    font-variant-numeric: tabular-nums;
    overflow-wrap: anywhere;
    max-width: 100%;
  }
  .text {
    display: -webkit-box;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
    overflow-wrap: anywhere;
    font-size: 1rem;
    font-weight: 500;
    color: var(--text);
  }
  .row[aria-current] {
    box-shadow: inset 0.1875rem 0 var(--primary);
    background: var(--primary-tint);
  }
  .row[aria-current] .text,
  .row[aria-current] .number,
  .row:hover .text {
    color: var(--primary);
  }
  .row:enabled:active {
    transform: none;
    background: var(--primary-border);
  }
  .empty {
    flex-direction: column;
    padding-block: 4rem;
    gap: 1rem;
  }
  @media (max-width: 65rem) {
    .columns {
      display: none;
    }
    button.row {
      grid-template-columns: 2rem minmax(0, 1fr) auto 1.25rem;
      gap: 0.375rem 0.75rem;
    }
    .text {
      grid-column: 2 / 4;
    }
    .kind {
      grid-column: 2;
    }
    .row :global(svg) {
      grid-row: 1 / 3;
      grid-column: 4;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    nav {
      animation: reveal var(--motion-move);
    }
    .text {
      transition: color var(--motion-color);
    }
  }
  @keyframes reveal {
    from {
      opacity: 0;
    }
  }
  @media (width < 48rem) {
    header {
      gap: 0.5rem;
      padding-block: 1rem;
    }
    h2 {
      font-size: 1.25rem;
    }
    .search {
      width: 100%;
      order: 1;
    }
    .actions {
      flex-wrap: wrap;
    }
    button.row {
      padding: 0.875rem 0.25rem;
      gap: 0.375rem 0.5rem;
      grid-template-columns: 1.625rem minmax(0, 1fr) auto 1.25rem;
    }
    .score {
      max-width: 6rem;
    }
  }
</style>
