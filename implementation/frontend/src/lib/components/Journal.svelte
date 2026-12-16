<script lang="ts">
  import { page } from "$app/state";
  import { changeQuery } from "$lib/ts/navigation";
  import { JournalState } from "$lib/monitoring/journal.svelte";

  import { eventInfo, eventTypes, explanation } from "$lib/monitoring/event-presentation";
  import { confirmed, counters } from "$lib/monitoring/events";
  import { duration, date, clock } from "$lib/monitoring/format";
  import { studentLabels } from "$lib/student-directory.svelte";
  import Icon from "./Icon.svelte";
  import { ReloadIcon, Sorting01Icon } from "$lib/icons/ui";
  let {
    token,
    sessionId,
    attemptId,
    showReview = false,
    questions = []
  }: { token: string; sessionId: string; attemptId?: string; showReview?: boolean; questions?: string[] } = $props();
  const journal = $derived(new JournalState(token, sessionId, attemptId));
  const rows = $derived(journal.events.items ?? []);
  const log = $derived(journal.log);
  const loaded = $derived(journal.events.items !== undefined);
  const error = $derived(journal.events.error);
  const names = studentLabels(() => token);
  const type = $derived(page.url.searchParams.get("event") ?? "");
  const query = $derived(page.url.searchParams.get("search") ?? "");
  const asc = $derived(page.url.searchParams.get("order") === "asc");
  const count = $derived(counters(rows));
  const visible = $derived(
    rows
      .filter((item) => !type || item.signal.type === type)
      .filter((item) => {
        const name = names.label(item.studentId, true);
        const text = item.signal.type === "text_pasted" ? item.signal.text : "";
        return [name, text, eventInfo[item.signal.type]?.label, explanation(confirmed(item)), item.questionId]
          .join(" ")
          .toLowerCase()
          .includes(query.toLowerCase());
      })
      .sort((a, b) => (asc ? 1 : -1) * (a.occurredAt.localeCompare(b.occurredAt) || a.sequence - b.sequence))
  );
  $effect(() => journal.events.start());
  $effect(() => names.lookup(Array.from(new Set(rows.map((row) => row.studentId)))));
</script>

<section class="stack">
  <div class="spread">
    <h2>Журнал действий</h2>
    <button onclick={() => journal.events.refresh()}><Icon data={ReloadIcon} />Обновить</button>
  </div>
  <p class="quiet">
    Сигналы браузера дают контекст. Сочетания клавиш и изменения размера окна могут сработать случайно. Они не
    доказывают нарушение и не влияют на балл.
  </p>
  {#if error}<p role="alert" class="error">
      {error}
      {#if loaded}Последние полученные данные сохранены на экране.{/if}
    </p>{/if}
  {#if showReview && attemptId && log?.finishedAt}
    <a href={"/sessions/" + sessionId + "/results?attempt=" + attemptId}>Ответы и оценка</a>
  {/if}
  {#if log}
    <div class="line">
      <strong>Длительность · {duration(log.durationMs)}</strong><span>Вне окна · {duration(log.awayMs)}</span><span
        >Без данных · {duration(log.unknownMs)}</span
      >
    </div>
    <details>
      <summary>Интервалы присутствия</summary>
      {#each log.intervals as interval}<p>
          {clock(interval.from)} — {clock(interval.to)} · {interval.kind === "active"
            ? "В окне"
            : interval.kind === "away"
              ? "Вне окна"
              : "Нет данных"} · {duration(interval.to - interval.from)}
        </p>{:else}<p>Образцов пока нет.</p>{/each}
    </details>
  {/if}
  <div class="counts">
    {#each eventTypes.filter((kind) => kind !== "page_visible" && kind !== "window_focused") as kind}
      <button aria-pressed={type === kind} onclick={() => changeQuery("event", type === kind ? null : kind)}
        ><Icon data={eventInfo[kind].icon} />{eventInfo[kind].label}<strong>{count[kind] ?? 0}</strong></button
      >{/each}
  </div>
  <div class="line">
    <input
      type="search"
      aria-label="Поиск по журналу"
      placeholder="Студент, действие, текст"
      value={query}
      oninput={(event) => void changeQuery("search", event.currentTarget.value)}
    />
    <select
      aria-label="Тип события"
      value={type}
      onchange={(event) => void changeQuery("event", event.currentTarget.value)}
      ><option value="">Все события</option>{#each eventTypes as kind}<option value={kind}
          >{eventInfo[kind].label}</option
        >{/each}</select
    >
    <button onclick={() => changeQuery("order", asc ? null : "asc")}
      ><Icon data={Sorting01Icon} />{asc ? "Сначала старые" : "Сначала новые"}</button
    >
  </div>
  {#if !loaded && !error}<p role="status">Загружаем журнал…</p>{/if}
  <ul class="rows">
    {#each visible as row (row.eventId)}
      {@const item = confirmed(row)}
      {@const info = eventInfo[item.type]}
      <li>
        <details>
          <summary
            ><span class="line"
              ><Icon data={info.icon} /><strong>{info.label}</strong><time>{date(item.occurredAt)}</time
              >{#if !attemptId}<span>{names.label(item.studentId, true)}</span>{/if}</span
            ></summary
          >
          <p>{explanation(item)}</p>
          {#if item.type === "text_pasted"}<pre>{item.payload.text}</pre>{/if}
          <small
            >Получено {date(item.receivedAt)} · Вкладка {item.pageInstanceId.slice(0, 8)} · Событие №{item.sequence}{questions.includes(
              item.questionId
            )
              ? " · Вопрос " + (questions.indexOf(item.questionId) + 1)
              : ""}</small
          >
          {#if !attemptId}<p>
              <a href={"/sessions/" + sessionId + "/journal?attempt=" + item.attemptId}>Открыть попытку</a>
            </p>{/if}
        </details>
      </li>
    {:else}{#if loaded}<li class="quiet">
          {query || type ? "Совпадений нет" : "Зафиксированных действий пока нет"}
        </li>{/if}{/each}
  </ul>
</section>

<style>
  .counts {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(15rem, 1fr));
    gap: 0.5rem;
  }
  .counts button {
    justify-content: start;
    text-align: left;
  }
  .counts strong {
    margin-left: auto;
    font-variant-numeric: tabular-nums;
  }
  [aria-pressed="true"] {
    background: var(--primary-tint);
    border-color: var(--primary);
  }
  .line input,
  .line select {
    width: min(100%, 20rem);
  }
  summary .line {
    display: inline-flex;
  }
  time,
  small {
    color: var(--muted);
    font-size: 0.875rem;
  }
  pre {
    white-space: pre-wrap;
    overflow-wrap: anywhere;
    padding: 1rem;
    background: var(--code-surface);
  }
</style>
