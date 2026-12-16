<script lang="ts">
  import { untrack } from "svelte";
  import { userLabel } from "$lib/api";
  import Icon from "../Icon.svelte";
  import PageControls from "../PageControls.svelte";
  import { Search01Icon } from "$lib/icons/ui";
  import { rosterPageSize } from "$lib/student-directory.svelte";
  import { RosterDirectory } from "./roster-directory.svelte";
  import { filters, matches, activity, type Filter, type Participant } from "./roster";

  let {
    rows,
    closed,
    token,
    id,
    monitoring
  }: { rows: Participant[]; closed: boolean; token: string; id: string; monitoring: boolean } = $props();
  const directory = new RosterDirectory();
  let query = $state("");
  let filter = $state<Filter | null>(null);
  let page = $state(1);
  let retry = $state(0);
  let area: HTMLElement;
  const rosterKey = $derived(rows.map((row) => row.studentId).join(","));
  $effect(() => {
    const ids = rosterKey ? rosterKey.split(",") : [];
    const currentToken = token;
    retry;
    const controller = new AbortController();
    untrack(() => void directory.load(ids, currentToken, controller.signal));
    return () => controller.abort();
  });
  const stats = $derived(
    filters.map((item) => ({ ...item, count: rows.filter((row) => matches(row, item.key, closed)).length }))
  );
  const sorted = $derived.by(() => {
    const words = query.trim().toLocaleLowerCase("ru").split(/\s+/);
    const people = rows
      .filter((row) => !filter || matches(row, filter, closed))
      .map((row) => {
        const user = directory.users.get(row.studentId);
        const name = user ? userLabel(user) : directory.loading ? "Загрузка…" : "Студент недоступен";
        return { row, name, group: user?.groupId ?? "—" };
      });
    return people
      .filter((person) => {
        if (!words[0]) return true;
        const text = (person.name + " " + person.group).toLocaleLowerCase("ru");
        return words.every((word) => text.includes(word));
      })
      .sort((a, b) => a.name.localeCompare(b.name, "ru") || a.group.localeCompare(b.group, "ru"));
  });
  const pages = $derived(Math.ceil(sorted.length / rosterPageSize));
  const shownPage = $derived(Math.min(page, Math.max(1, pages)));
  const shown = $derived(sorted.slice((shownPage - 1) * rosterPageSize, shownPage * rosterPageSize));
  function reset() {
    query = "";
    filter = null;
    page = 1;
  }
</script>

<section bind:this={area} aria-label="Участники">
  <div class="summary" role="group" aria-label="Фильтр по участию">
    {#each stats as item}
      <button
        type="button"
        aria-pressed={filter === item.key}
        onclick={() => {
          filter = filter === item.key ? null : item.key;
          page = 1;
        }}
      >
        <span>{item.label}</span><strong>{item.count}</strong>
      </button>
    {/each}
  </div>
  <div class="heading">
    <h2>Участники</h2>
    {#if filter || query}<span class="quiet" role="status">Найдено {sorted.length}</span>
      <button class="clear" onclick={reset}>Сбросить</button>{/if}
    <PageControls page={shownPage} {pages} label="Страницы участников над таблицей" change={(next) => (page = next)} />
    <div class="search">
      <Icon data={Search01Icon} size={19} strokeWidth={1.5} />
      <input
        type="search"
        aria-label="Поиск участников"
        placeholder="Поиск по ФИО или группе"
        maxlength="300"
        bind:value={query}
        oninput={() => (page = 1)}
      />
    </div>
  </div>
  {#if directory.error}
    <div class="line" role="alert">{directory.error}<button onclick={() => retry++}>Повторить</button></div>
  {/if}
  {#if shown.length}
    <table aria-label="Назначенные студенты">
      <thead
        ><tr>
          <th>Студент</th><th>Группа</th>
          {#if !closed}<th>Подключение</th>{/if}
          <th>Статус</th><th>Сдано попыток</th>
          {#if monitoring && !closed}<th aria-label="Журнал"></th>{/if}
        </tr></thead
      >
      <tbody>
        {#each shown as person (person.row.studentId)}
          {@const p = person.row}
          <tr>
            <td
              >{person.name}{#if !p.eligible}<small>Снят с назначения</small>{/if}</td
            >
            <td>{person.group}</td>
            {#if !closed}<td
                ><span class="connection" class:online={p.connected}>{p.connected ? "Подключён" : "Не подключён"}</span
                ></td
              >{/if}
            <td
              ><span class:active={!!p.attemptId} class:done={!p.attemptId && p.submittedAttempts > 0}
                >{activity(p, closed)}</span
              ></td
            >
            <td class="numeric">{p.submittedAttempts}</td>
            {#if monitoring && !closed}<td
                >{#if p.attemptId}<a href={"/sessions/" + id + "/journal?attempt=" + p.attemptId}>Журнал</a>{/if}</td
              >{/if}
          </tr>
        {/each}
      </tbody>
    </table>
    <div class="pages">
      <PageControls
        page={shownPage}
        {pages}
        label="Страницы участников"
        change={(next) => {
          page = next;
          area.scrollIntoView({ block: "start" });
        }}
      />
    </div>
  {:else}
    <p class="empty" role="status">
      {directory.loading
        ? "Ищем участников…"
        : rows.length
          ? "Участники по этим условиям не найдены."
          : "В назначенных группах пока нет студентов."}
    </p>
  {/if}
</section>

<style>
  section {
    min-width: 0;
    scroll-margin-top: 1rem;
  }
  .summary {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 1px;
    padding: 1px;
    border-radius: var(--radius-large);
    background: var(--border);
    overflow: hidden;
  }
  .summary button {
    display: flex;
    flex-direction: column;
    align-items: flex-start;
    justify-content: space-between;
    gap: 0.25rem;
    padding: 1rem 1.25rem;
    border: none;
    border-radius: 0;
    text-align: left;
    background: var(--editor-surface);
    color: var(--muted);
    font-weight: 500;
  }
  .summary button:enabled:hover,
  .summary button[aria-pressed="true"] {
    background: var(--primary-tint);
    color: var(--primary);
  }
  .summary button[aria-pressed="true"] {
    box-shadow: inset 0 -0.1875rem var(--primary);
  }
  .summary button:focus-visible {
    outline-offset: -0.1875rem;
  }
  strong {
    color: var(--text);
    font-size: 1.75rem;
    font-weight: 650;
    font-variant-numeric: tabular-nums;
  }
  .heading {
    flex-wrap: wrap;
    display: flex;
    align-items: center;
    gap: 0.875rem;
    margin: 1.5rem 0 1rem;
  }
  .heading :global(nav) {
    font-size: 0.875rem;
  }
  .heading :global(nav button) {
    padding: 0.5rem 0.75rem;
  }
  .clear {
    padding: 0.375rem 0.625rem;
    border: none;
  }
  .search {
    position: relative;
    display: flex;
    align-items: center;
    margin-left: auto;
    width: min(24rem, 40%);
    color: var(--muted);
  }
  .search :global(svg) {
    position: absolute;
    left: 0.75rem;
    pointer-events: none;
  }
  .search input {
    padding-left: 2.5rem;
    font-size: 0.875rem;
  }
  table {
    width: 100%;
    border-collapse: collapse;
    line-height: 1.5;
  }
  th,
  td {
    padding: 0.875rem 0.75rem;
    text-align: left;
    border-bottom: 1px solid var(--border);
    font-size: 0.875rem;
  }
  th {
    padding-top: 0.5rem;
    padding-bottom: 0.625rem;
    color: var(--muted);
    font-weight: 550;
  }
  th:first-child,
  td:first-child {
    padding-left: 0;
    width: 36%;
  }
  td:first-child {
    overflow-wrap: anywhere;
    font-weight: 500;
    font-size: 1rem;
  }
  td:last-child,
  th:last-child {
    padding-right: 0;
  }
  .connection {
    display: inline-flex;
    align-items: center;
    gap: 0.5rem;
    color: var(--muted);
  }
  .connection::before {
    content: "";
    width: 0.5rem;
    height: 0.5rem;
    border-radius: 50%;
    background: var(--border-strong);
  }
  .connection.online::before {
    background: var(--success);
  }
  .active,
  .done {
    font-weight: 550;
  }
  .active {
    color: var(--primary);
  }
  .done {
    color: var(--success);
  }
  .pages {
    display: flex;
    justify-content: flex-end;
    margin-top: 1rem;
  }
  .empty {
    padding: 2rem 0;
    border-top: 1px solid var(--border);
    color: var(--muted);
    text-align: center;
  }
  small {
    display: block;
    font-weight: 400;
  }
  tbody tr:hover {
    background: var(--editor-surface);
  }
</style>
