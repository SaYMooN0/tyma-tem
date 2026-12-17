<script lang="ts">
  import { untrack, tick } from "svelte";
  import { page } from "$app/state";
  import { goto } from "$app/navigation";
  import Dialog from "./Dialog.svelte";
  import SignalChart from "./SignalChart.svelte";
  import { distribution, matchesLog, type CatalogQuestion, type LogMode } from "$lib/monitoring/signals";
  import type { EventKind } from "$lib/monitoring/events";
  import { JournalState } from "$lib/monitoring/journal.svelte";
  import { actions, actionTypes, explanation } from "$lib/monitoring/event-presentation";
  import { overview, timeline, type Entry } from "$lib/monitoring/timeline";
  import { date, clock } from "$lib/monitoring/format";
  import { rosterNames } from "./session/roster-directory.svelte";
  import { matchesPerson } from "./grading/sheet";
  import Icon from "./Icon.svelte";
  import { Sorting01Icon, ArrowRight02Icon } from "$lib/icons/ui";
  import PageControls from "./PageControls.svelte";
  import PresenceTimeline from "./PresenceTimeline.svelte";

  let {
    token,
    sessionId,
    attemptId,
    showReview = false,
    questions = [],
    catalog = [],
    monitoring = true
  }: {
    token: string;
    sessionId: string;
    attemptId?: string;
    showReview?: boolean;
    questions?: string[];
    catalog?: CatalogQuestion[];
    monitoring?: boolean;
  } = $props();
  const journal = $derived(new JournalState(token, sessionId, attemptId));
  $effect(() => journal.start(monitoring));
  const latest = $derived(timeline(journal.steps.items ?? [], journal.events.items ?? [], questions));
  // Пока преподаватель читает события, входящие записи не смещают строки и страницы.
  let snapshot = $state.raw<Entry[]>();
  const entries = $derived(snapshot ?? latest);
  const pending = $derived(latest.length - entries.length);
  const log = $derived(journal.log);
  const loaded = $derived(journal.steps.items !== undefined);
  const people = $derived(overview(entries, journal.roster.items ?? []));
  const names = rosterNames(
    () => [...people.keys()],
    () => token
  );
  const students = $derived(
    [...people]
      .map(([id, person]) => ({
        id,
        ...person,
        name: names.name(id),
        group: names.directory.users.get(id)?.groupId ?? ""
      }))
      .sort((a, b) => a.name.localeCompare(b.name, "ru"))
  );
  const groups = $derived([...new Set(students.map((p) => p.group).filter(Boolean))].sort());
  const view = $derived(page.shallow?.url ?? page.url);
  const group = $derived(attemptId ? "" : (view.searchParams.get("group") ?? ""));
  const selected = $derived(
    new Set((attemptId ? "" : (view.searchParams.get("people") ?? "")).split(",").filter(Boolean))
  );
  const scoped = $derived(
    students.filter((p) => (!group || p.group === group) && (!selected.size || selected.has(p.id)))
  );
  const audience = $derived(new Set(scoped.map((p) => p.id)));
  const initial = untrack(() => view.searchParams);
  const detailed = untrack(() => !!attemptId);
  let query = $state(detailed ? "" : (initial.get("search") ?? ""));
  let type = $state<Entry["kind"] | "">(detailed ? "" : (actionTypes.find((k) => k === initial.get("event")) ?? ""));
  let asc = $state(detailed || initial.get("order") === "asc");
  let interval = $state<number | null>(null);
  const range = $derived(interval != null ? log?.intervals[interval] : null);
  const requestedPage = Number(initial.get("journalPage"));
  let pageNumber = $state(!detailed && Number.isSafeInteger(requestedPage) && requestedPage > 0 ? requestedPage : 1);
  let returnEvent = $state(detailed ? null : initial.get("journalEvent"));
  let dialog: Dialog;
  let rows = $state<HTMLOListElement>();
  let chosen = $state(initial.get("question") ?? "");
  let ranked = $state(initial.get("chart") === "rank");
  const initialMode = initial.get("journalLog");
  let mode = $state<LogMode | null>(
    detailed
      ? null
      : initialMode === "question" || initialMode === "signals" || initialMode === "flow"
        ? initialMode
        : initialMode === "all" ||
            initial.has("journalEvent") ||
            initial.has("search") ||
            initial.has("event") ||
            requestedPage > 1
          ? "all"
          : null
  );
  let personId = $state(detailed ? "" : (initial.get("journalStudent") ?? ""));
  const ready = $derived(loaded && (!monitoring || !!journal.events.items || !!journal.events.error));
  const comparison = $derived(questions.length ? questions.map((id) => ({ id, title: "" })) : catalog);
  const included = $derived(
    entries.filter(
      (entry) => audience.has(entry.studentId) && (!range || (entry.time >= range.from && entry.time <= range.to))
    )
  );
  const chart = $derived(distribution(included, comparison));
  const activeQuestion = $derived(chart.byId.get(chosen));
  $effect(() => {
    if (mode && ready && !snapshot) {
      snapshot = latest;
      dialog.open();
    }
  });
  let selectionQuery = $state("");
  const choices = $derived(
    students.filter((p) => (!group || p.group === group) && matchesPerson(selectionQuery, p.name, p.group))
  );
  const filtered = $derived.by(() => {
    const byNumber = /^событие\s*№?\s*(\d+)$/iu.exec(query.trim());
    const words = query.trim().toLocaleLowerCase("ru").split(/\s+/);
    return included.filter((entry) => {
      if (!matchesLog(entry, mode ?? "all", chosen, personId)) return false;
      if (!words[0]) return true;
      const signal = entry.signal;
      if (byNumber) return signal?.sequence === Number(byNumber[1]);
      const text = [
        signal && "Событие №" + signal.sequence,
        signal && "Вкладка " + signal.pageInstanceId.slice(0, 8),
        names.name(entry.studentId),
        names.directory.users.get(entry.studentId)?.groupId,
        actions[entry.kind].label,
        entry.position != null ? "Вопрос " + (entry.position + 1) : "",
        signal ? explanation(signal) : "",
        entry.questionId,
        entry.questionId && chart.byId.get(entry.questionId)?.title,
        entry.questionId && "Вопрос " + (chart.byId.get(entry.questionId)?.number ?? ""),
        signal?.type === "text_pasted" ? signal.payload.text : ""
      ]
        .join(" ")
        .toLocaleLowerCase("ru");
      return words.every((word) => text.includes(word));
    });
  });
  const counts = $derived.by(() => {
    const map = new Map<Entry["kind"], number>();
    for (const entry of filtered) map.set(entry.kind, (map.get(entry.kind) ?? 0) + 1);
    return map;
  });
  const events = $derived(filtered.filter((item) => !type || item.kind === type));
  const pageSize = 40;
  const pages = $derived(Math.ceil(events.length / pageSize));
  const current = $derived(Math.min(pageNumber, Math.max(1, pages)));
  const visible = $derived(
    !mode
      ? []
      : asc
        ? events.slice((current - 1) * pageSize, current * pageSize)
        : events
            .slice(Math.max(0, events.length - current * pageSize), events.length - (current - 1) * pageSize)
            .reverse()
  );
  const subject = $derived(students[0]);
  const number = $derived(attemptId ? subject?.attempts.get(attemptId) : null);
  const finished = $derived(log?.finishedAt || entries.some((e) => e.kind === "Submitted"));

  function eventKey(entry: Entry) {
    return entry.signal ? entry.id : [entry.attemptId, entry.at, entry.kind, entry.position].join("~");
  }
  $effect(() => {
    if (
      !returnEvent ||
      !loaded ||
      (monitoring && !journal.events.items && !journal.events.error) ||
      names.directory.loading
    )
      return;
    const index = events.findIndex((entry) => eventKey(entry) === returnEvent);
    if (index < 0) return;
    const id = "journal-" + events[index].id;
    pageNumber = 1 + Math.floor((asc ? index : events.length - 1 - index) / pageSize);
    returnEvent = null;
    requestAnimationFrame(() => {
      const link = document.getElementById(id);
      link?.focus({ preventScroll: true });
      link?.scrollIntoView({ block: "center" });
    });
  });
  function updateParams(values: Record<string, string | null>) {
    if (attemptId) return;
    const url = new URL(view.href);
    for (const [key, value] of Object.entries(values)) {
      if (value) url.searchParams.set(key, value);
      else url.searchParams.delete(key);
    }
    if (url.href !== view.href) void goto(url, { shallow: true, replace: true, reset: false });
  }
  function filter(key: string, value: string | null, next = 1) {
    pageNumber = next;
    returnEvent = null;
    updateParams({ journalEvent: null, journalPage: null, [key]: value });
    if (mode && rows) rows.scrollTop = 0;
  }
  function show(next: LogMode | null, question = chosen, student = "", kind: EventKind | "" = "") {
    chosen = question;
    personId = student;
    type = kind;
    query = "";
    pageNumber = 1;
    returnEvent = null;
    mode = next;
    if (!next) snapshot = undefined;
    updateParams({
      journalLog: mode,
      question,
      journalStudent: student,
      search: null,
      event: kind,
      journalPage: null,
      journalEvent: null
    });
    if (rows) rows.scrollTop = 0;
  }
  async function refreshLog() {
    if (!pending || !rows) return;
    const top = rows.getBoundingClientRect().top;
    const anchor = [...rows.children].findIndex((row) => row.getBoundingClientRect().bottom > top);
    const entry = visible[anchor];
    const offset = rows.children[anchor]?.getBoundingClientRect().top ?? top;
    snapshot = latest;
    if (!entry) return;
    const key = eventKey(entry);
    const index = events.findIndex((item) => eventKey(item) === key);
    if (index < 0) return;
    const next = 1 + Math.floor((asc ? index : events.length - 1 - index) / pageSize);
    pageNumber = next;
    updateParams({ journalPage: next > 1 ? String(next) : null });
    await tick();
    if (!rows) return;
    const row = rows.children[visible.findIndex((item) => eventKey(item) === key)];
    if (row) rows.scrollTop += row.getBoundingClientRect().top - offset;
  }
  function toggle(id: string) {
    const ids = new Set(selected);
    if (ids.has(id)) ids.delete(id);
    else ids.add(id);
    filter("people", [...ids].join(","));
  }
  function attemptLink(id: string, event?: Entry) {
    const params = new URLSearchParams(view.search);
    params.set("attempt", id);
    if (current > 1) params.set("journalPage", String(current));
    else params.delete("journalPage");
    if (event) params.set("journalEvent", eventKey(event));
    else params.delete("journalEvent");
    return "?" + params;
  }
</script>

<section class="journal stack">
  <header class="spread">
    <div>
      <h2>Журнал действий</h2>
      {#if attemptId && subject && showReview}
        <p class="break">
          {subject.name} · {subject.group}
          {#if number}· Попытка №{number}{/if}
        </p>
      {/if}
    </div>
    {#if showReview && attemptId && finished}
      <a class="button" href={"/sessions/" + sessionId + "/results?attempt=" + attemptId}
        >Ответы и оценка <Icon data={ArrowRight02Icon} size={16} /></a
      >
    {/if}
    {#if !attemptId}
      <div class="scope">
        <select aria-label="Группа" value={group} onchange={(event) => filter("group", event.currentTarget.value)}>
          <option value="">Все группы</option>
          {#each groups as id}<option value={id}>{id}</option>{/each}
        </select>
        <details class="choose">
          <summary>{selected.size ? "Выбрано · " + selected.size : "Все студенты · " + scoped.length}</summary>
          <div class="options">
            <input
              type="search"
              aria-label="Поиск студентов"
              placeholder="ФИО или группа"
              bind:value={selectionQuery}
            />
            {#if selected.size}<button onclick={() => filter("people", null)}>Снять выбор</button>{/if}
            <div class="people">
              {#each choices as person (person.id)}
                <div class="person">
                  <label>
                    <input type="checkbox" checked={selected.has(person.id)} onchange={() => toggle(person.id)} />
                    <span>{person.name} <small>{person.group}</small></span>
                  </label>
                  <div class="line">
                    {#each person.attempts as [id, n]}
                      <a href={attemptLink(id)} aria-label={"Открыть попытку №" + n + " · " + person.name}
                        >№{n ?? "—"}</a
                      >
                    {:else}<small>Не приступал</small>{/each}
                    {#if person.attempts.size}<small>Сдано · {person.submitted} · Сигналов · {person.signals}</small
                      >{/if}
                  </div>
                </div>
              {:else}<p class="quiet">Студентов не найдено</p>{/each}
            </div>
          </div>
        </details>
      </div>
    {/if}
  </header>
  {#each [journal.steps, journal.roster, journal.events] as source}
    {#if source.error}<p role="alert" class="line error">
        {source.error}
        {#if source.items}Показаны последние данные.{/if}<button onclick={() => source.refresh()}>Повторить</button>
      </p>{/if}
  {/each}
  {#if names.directory.error}<p role="alert" class="line error">
      {names.directory.error}<button onclick={names.retry}>Повторить</button>
    </p>{/if}
  {#if !attemptId && loaded}
    <div class="stats">
      <span>Студентов <strong>{scoped.length}</strong></span>
      <span>Попыток <strong>{scoped.reduce((n, p) => n + p.attempts.size, 0)}</strong></span>
      <span>Сдано <strong>{scoped.reduce((n, p) => n + p.submitted, 0)}</strong></span>
      {#if monitoring && journal.events.items}
        <span>Сигналов <strong>{chart.total}</strong></span>
        <span>Студентов с сигналами <strong>{chart.people}</strong></span>
      {/if}
    </div>
    {#if selected.size}
      <div class="line">
        {#each students.filter((p) => selected.has(p.id)) as student (student.id)}
          <button onclick={() => toggle(student.id)} aria-label={"Снять выбор · " + student.name}
            >{student.name} ×</button
          >
        {/each}
        <button onclick={() => filter("people", null)}>Все студенты</button>
      </div>
    {/if}
  {/if}
  {#if log}
    <PresenceTimeline
      {log}
      bind:interval={
        () => interval,
        (value) => {
          interval = value;
          pageNumber = 1;
        }
      }
    />
  {:else if attemptId && loaded && !entries.length}
    <p class="quiet">В этой сессии нет данных о попытке.</p>
  {/if}
  {#if !ready && !journal.steps.error}<p role="status">Загружаем журнал…</p>{/if}
  {#if ready}
    {#if monitoring}
      {#if journal.events.items}
        <SignalChart
          data={chart}
          {chosen}
          {ranked}
          select={(id) => {
            chosen = id;
            filter("question", id);
          }}
          changeView={(v) => {
            ranked = v;
            filter("chart", v ? "rank" : null);
          }}
          examine={(id, student, kind) => show("question", id, student, kind)}
          name={names.name}
          attemptOrder={!!questions.length}
          single={!!attemptId}
        />
      {/if}
      <p class="quiet">
        Сигналы браузера не доказывают нарушение и не влияют на балл. Возврат в окно и на вкладку виден только в полном
        журнале.
      </p>
    {:else}
      <p class="quiet">Сбор сигналов браузера отключён для этой сессии.</p>
    {/if}
    <div class="line actions">
      <button onclick={() => show("all")}>Все события · {included.length}</button>
      {#if monitoring && journal.events.items}
        <button onclick={() => show("signals")}>Сигналы браузера · {chart.total}</button>
        <button onclick={() => show("flow")}>Ход теста · {included.filter((e) => !e.signal).length}</button>
      {/if}
    </div>
  {/if}
  <Dialog
    bind:this={dialog}
    framed
    label={mode === "question"
      ? "Сигналы вопроса " + (activeQuestion?.number ? "№" + activeQuestion.number : chosen.slice(0, 6))
      : mode === "flow"
        ? "Ход теста"
        : mode === "signals"
          ? "Сигналы браузера"
          : "Все события"}
    width="66rem"
    onclose={() => show(null)}
  >
    {#if mode}
      <div class="log stack">
        {#if personId}
          <div>
            <button
              onclick={() => {
                personId = "";
                filter("journalStudent", null);
              }}
              aria-label="Снять фильтр по студенту">{names.name(personId)} ×</button
            >
          </div>
        {/if}
        <div class="controls">
          <input
            type="search"
            aria-label="Поиск по журналу"
            placeholder={attemptId ? "Вопрос, действие, текст" : "Студент, действие, текст"}
            value={query}
            oninput={(event) => {
              query = event.currentTarget.value;
              filter("search", query);
            }}
          />
          <select
            aria-label="Тип события"
            value={type}
            onchange={(e) => {
              type = actionTypes.find((kind) => kind === e.currentTarget.value) ?? "";
              filter("event", type);
            }}
          >
            <option value="">Все типы · {filtered.length}</option>
            {#each actionTypes as kind}
              {#if counts.has(kind) || type === kind}
                <option value={kind}>{actions[kind].label} · {counts.get(kind) ?? 0}</option>
              {/if}
            {/each}
          </select>
          <button
            class="sort"
            aria-label={asc ? "Сначала старые" : "Сначала новые"}
            title={asc ? "Сначала старые" : "Сначала новые"}
            onclick={() => {
              asc = !asc;
              filter("order", asc ? "asc" : null);
            }}><Icon data={Sorting01Icon} /><span class="full">Сначала </span>{asc ? "старые" : "новые"}</button
          >
        </div>

        {#if loaded}
          <div class="spread page">
            <div class="spread counts">
              <small role="status">Событий · {events.length}</small>
              <button class="updates" aria-disabled={!pending} onclick={refreshLog}
                >{pending ? "Обновить · +" + pending : "Новых событий нет"}</button
              >
            </div>
            <PageControls
              page={current}
              {pages}
              label="Страницы журнала"
              change={(n) => filter("journalPage", n > 1 ? String(n) : null, n)}
            />
          </div>
        {/if}
        <ol class="rows" bind:this={rows}>
          {#each visible as entry (entry.id)}
            {@const info = actions[entry.kind]}
            {@const signal = entry.signal}
            {@const name = names.name(entry.studentId)}
            {@const q = entry.questionId ? chart.byId.get(entry.questionId) : undefined}
            <li class:single={!!attemptId}>
              <time datetime={entry.at} title={date(entry.at)}
                >{clock(entry.at)}<small>{new Date(entry.at).toLocaleDateString("ru-RU")}</small></time
              >
              <div class="entry" class:signal={!!signal} class:done={entry.kind === "Submitted"}>
                <div class="symbol"><Icon data={info.icon} size={18} /></div>
                <div>
                  <strong>{info.label}</strong>
                  {#if q?.number}<small>
                      · Вопрос №{q.number}{#if entry.position != null && !questions.length && q.number !== entry.position + 1}
                        · позиция {entry.position + 1}{/if}</small
                    >
                  {:else if entry.position != null}<small> · Позиция {entry.position + 1}</small>
                  {:else if entry.questionId}<small> · ID {entry.questionId.slice(0, 6)}</small>{/if}
                  {#if signal}
                    <details class="signal-info">
                      <summary>{explanation(signal)} <small>· Событие №{signal.sequence}</small></summary>
                      {#if signal.type === "text_pasted"}<pre>{signal.payload.text}</pre>{/if}
                      <small>Получено {date(signal.receivedAt)} · Вкладка {signal.pageInstanceId.slice(0, 8)}</small>
                    </details>
                  {/if}
                </div>
              </div>
              {#if !attemptId}
                <a
                  class="student"
                  id={"journal-" + entry.id}
                  href={attemptLink(entry.attemptId, entry)}
                  aria-label={"Открыть попытку №" + entry.attemptNumber + " · " + name}
                >
                  <span
                    >{name}<small
                      >{names.directory.users.get(entry.studentId)?.groupId} · Попытка №{entry.attemptNumber ??
                        "—"}</small
                    ></span
                  >
                  <Icon data={ArrowRight02Icon} size={16} />
                </a>
              {/if}
            </li>
          {:else}
            {#if loaded}<li class="quiet">
                {query || type || selected.size || group || range
                  ? "Совпадений нет"
                  : "Зафиксированных действий пока нет"}
              </li>{/if}
          {/each}
        </ol>
      </div>
    {/if}
  </Dialog>
</section>

<style>
  .journal {
    container-type: inline-size;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.875rem;
  }
  header p {
    margin-top: 0.375rem;
  }
  .scope,
  .controls,
  .stats {
    display: flex;
    align-items: start;
    gap: 0.5rem;
    flex-wrap: wrap;
  }
  .scope select,
  .controls input {
    width: auto;
  }
  .controls input {
    flex: 1;
    min-width: min(100%, 13rem);
  }
  .stats {
    background: var(--editor-surface);
    border-radius: var(--radius-large);
    padding: 0.875rem 1rem;
    gap: 0.625rem 2rem;
    font-size: 0.9375rem;
    color: var(--muted);
  }
  .stats strong {
    font-variant-numeric: tabular-nums;
    color: var(--primary);
    margin-left: 0.25rem;
  }
  .choose {
    max-width: 100%;
    min-width: 0;
  }
  .choose > summary,
  .sort {
    min-height: 2.625rem;
    padding: 0.5rem 0.875rem;
    border: 1px solid var(--border-strong);
    border-radius: var(--radius);
    font-size: 0.875rem;
    margin-bottom: 0;
  }
  .choose[open] {
    flex-basis: 100%;
  }
  .choose[open] > summary {
    background: var(--primary-tint);
  }
  .options {
    display: grid;
    gap: 0.5rem;
    border: 1px solid var(--border);
    border-radius: var(--radius);
    padding: 0.75rem;
    margin-top: 0.375rem;
  }
  .scope:has(details[open]) {
    width: 100%;
  }
  .people {
    max-height: min(45dvh, 22rem);
    overflow: auto;
    overscroll-behavior: contain;
  }
  .person,
  .person label {
    display: flex;
    align-items: center;
    gap: 0.5rem;
    min-height: 2.625rem;
    overflow-wrap: anywhere;
  }
  .person {
    justify-content: space-between;
    border-top: 1px solid var(--border);
    padding-block: 0.375rem;
    flex-wrap: wrap;
  }
  .person a {
    padding: 0.5rem;
  }
  .controls select {
    width: min(37%, 20rem);
    font-size: 0.875rem;
    min-height: 2.625rem;
  }
  .page {
    gap: 0.375rem;
  }
  .counts {
    gap: 0.5rem;
  }
  .updates {
    font-size: 0.8125rem;
    padding: 0.25rem 0.375rem;
  }
  .sort {
    gap: 0.25rem;
  }
  .log {
    container-type: inline-size;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.625rem;
  }
  .actions {
    gap: 0.5rem;
  }
  .updates[aria-disabled="true"] {
    color: var(--muted);
    border-color: transparent;
    cursor: default;
    background: transparent;
    font-weight: 400;
  }
  .rows {
    height: min(50dvh, 33rem);
    overscroll-behavior: contain;
    scrollbar-gutter: stable;
    overflow: auto;
    padding-inline: 0.25rem;
    overflow-anchor: none;
    border-top: 1px solid var(--border);
  }
  .rows li {
    display: grid;
    grid-template-columns: 6rem minmax(0, 1.4fr) minmax(0, 1fr);
    gap: 0.625rem;
    align-items: center;
    overflow-wrap: anywhere;
    padding-block: 0.625rem;
  }
  .rows li.quiet {
    display: block;
  }
  .rows li.single {
    grid-template-columns: 6rem minmax(0, 1fr);
  }
  time {
    font-variant-numeric: tabular-nums;
    font-weight: 550;
    font-size: 0.9375rem;
  }
  time small,
  .student small {
    display: block;
    font-weight: 400;
    font-size: 0.8125rem;
  }
  .entry,
  .student {
    display: flex;
    align-items: center;
    gap: 0.625rem;
    font-size: 0.9375rem;
  }
  .student {
    justify-content: space-between;
    text-decoration: none;
    min-height: 2.625rem;
  }
  .student:hover {
    text-decoration: underline;
  }
  .entry strong {
    font-weight: 600;
  }
  .symbol {
    width: 2.125rem;
    height: 2.125rem;
    flex: none;
    display: grid;
    place-items: center;
    border-radius: 50%;
    color: var(--primary);
    background: var(--primary-tint);
  }
  .signal .symbol {
    color: var(--warning);
    background: color-mix(in srgb, var(--warning) 8%, white);
  }
  .done .symbol {
    color: var(--success);
    background: color-mix(in srgb, var(--success) 8%, white);
  }
  .signal-info summary {
    color: var(--muted);
    font-weight: 400;
    font-size: 0.875rem;
    padding-block: 0.25rem;
  }
  pre {
    white-space: pre-wrap;
    max-height: 10rem;
    overflow: auto;
    overflow-wrap: anywhere;
    background: var(--code-surface);
    padding: 0.75rem;
  }
  @container (width<41rem) {
    .log .rows li,
    .log .rows li.single {
      grid-template-columns: 4.875rem minmax(0, 1fr);
      align-items: start;
      gap: 0.375rem 0.5rem;
    }
    .log .rows li.quiet {
      display: block;
    }
    .student {
      grid-column: 2;
      font-size: 0.875rem;
    }
    .entry {
      align-items: start;
      gap: 0.5rem;
      font-size: 0.875rem;
    }
    .entry small {
      font-size: 0.8125rem;
    }

    time small {
      font-size: 0.75rem;
    }
    .scope {
      width: 100%;
    }
    .scope select,
    .choose {
      flex: auto;
    }
    .controls input {
      flex-basis: 100%;
    }
    .controls select {
      flex: 1;
      min-width: 0;
    }
    .controls .sort {
      flex: none;
    }
    .controls .full {
      display: none;
    }
    .counts {
      width: 100%;
    }
    .page :global(nav) {
      width: 100%;
      gap: 0.375rem;
      justify-content: space-between;
      font-size: 0.8125rem;
    }
    .page :global(nav button) {
      padding-inline: 0.5rem;
    }
    .stats span:nth-child(5) {
      grid-column: 1/-1;
    }
    .rows {
      height: min(48dvh, 30rem);
    }
    .log .entry {
      display: block;
    }
    .log .symbol {
      display: none;
    }

    .stats {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.5rem;
      font-size: 0.875rem;
    }
    .choose > summary,
    .sort {
      padding-inline: 0.5rem;
    }
  }
</style>
