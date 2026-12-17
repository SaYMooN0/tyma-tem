<script lang="ts">
  import { tick } from "svelte";
  import { page as route } from "$app/state";
  import { goto } from "$app/navigation";
  import { changeQuery } from "$lib/ts/navigation";
  import { failureText } from "$lib/ts/backend-result";
  import { ApiResultsService as results, type Results } from "$lib/ts/backend/results";
  import { LiveList } from "$lib/ts/live-list.svelte";
  import { rosterPageSize } from "../student-directory.svelte";
  import { rosterNames } from "./session/roster-directory.svelte";
  import { points, statuses } from "./history/review";
  import { matchesPerson, pending, status, type Attempt } from "./grading/sheet";
  import ConfirmAction from "./ConfirmAction.svelte";
  import Grading from "./grading/Grading.svelte";
  import StatusLabel from "./StatusLabel.svelte";
  import PageControls from "./PageControls.svelte";
  import { ArrowDown01Icon, ArrowUp01Icon, CheckmarkCircle02Icon } from "$lib/icons/ui";
  import Icon from "./Icon.svelte";

  let { token, sessionId }: { token: string; sessionId: string } = $props();
  const list = new LiveList<Results>(async (signal) => {
    const response = await results.sheet(fetch, token, sessionId, signal);
    return response.isOk ? { isOk: true, items: [response] } : response;
  }, 8000);
  $effect(() => list.start());
  const sheet = $derived(list.items?.[0]);
  const selectedId = $derived(route.url.searchParams.get("attempt"));
  const filter = $derived(route.url.searchParams.get("status") ?? "");
  const query = $derived(route.url.searchParams.get("q") ?? "");
  const people = $derived(sheet?.participants ?? []);
  let activeStudent = $state("");
  const names = rosterNames(
    () => [...people.map((p) => p.studentId), ...(activeStudent ? [activeStudent] : [])],
    () => token
  );
  const filtered = $derived(
    people
      .map((item) => ({ item, name: names.name(item.studentId) }))
      .filter(({ item, name }) => (!filter || status(item) === filter) && matchesPerson(query, name, item.groupId))
      .sort((a, b) => a.name.localeCompare(b.name, "ru") || a.item.studentId.localeCompare(b.item.studentId))
  );
  const queue = $derived(filtered.flatMap(({ item }) => pending(item).map((a) => a.attemptId)));
  const attempts = $derived(
    filtered.flatMap(({ item }) =>
      item.attempts.filter((a) => a.grade || a.status === "Pending").map((a) => a.attemptId)
    )
  );
  const pages = $derived(Math.ceil(filtered.length / rosterPageSize));
  const page = $derived(
    Math.min(Math.max(1, pages), Math.max(1, Math.trunc(Number(route.url.searchParams.get("p"))) || 1))
  );
  const visible = $derived(filtered.slice((page - 1) * rosterPageSize, page * rosterPageSize));
  let expanded = $state<string[]>([]);
  let error = $state("");
  let notice = $state("");
  let saving = $state(false);
  let confirmation: ConfirmAction;
  let returnTo: { top: number; id?: string } | undefined;

  function filterBy(key: string, value: string) {
    const url = new URL(route.url.href);
    url.searchParams.delete("p");
    if (value) url.searchParams.set(key, value);
    else url.searchParams.delete(key);
    void goto(url, { replace: true, reset: false });
  }
  async function open(id: string, student?: string) {
    notice = "";
    error = "";
    returnTo = { top: window.scrollY, id: student };
    await changeQuery("attempt", id, false);
    window.scrollTo(0, 0);
  }
  $effect(() => {
    if (selectedId || !returnTo) return;
    const { id, top } = returnTo;
    returnTo = undefined;
    const frame = requestAnimationFrame(() => {
      window.scrollTo(0, top);
      if (id) document.getElementById(id)?.focus({ preventScroll: true });
    });
    return () => cancelAnimationFrame(frame);
  });
  async function saveAndContinue(id: string | null) {
    void list.refresh();
    if (id) {
      await changeQuery("attempt", id, false);
      await tick();
      window.scrollTo(0, 0);
    }
  }
  async function select(student: string, attempt: Attempt) {
    if (saving || !attempt.grade) return;
    if (
      !(await confirmation.ask({
        title: "Заменить итоговый результат?",
        message: names.name(student) + " · Попытка №" + attempt.attemptNumber + " · " + points(attempt.grade),
        accept: "Зачесть попытку"
      }))
    )
      return;
    const latest = people.find((p) => p.studentId === student)?.attempts.find((a) => a.attemptId === attempt.attemptId);
    if (!latest?.grade || latest.grade.version !== attempt.grade.version) {
      error = "Баллы изменились. Проверьте обновлённый результат перед выбором.";
      return;
    }
    saving = true;
    error = "";
    notice = "";
    try {
      const result = await results.select(fetch, token, sessionId, student, attempt.attemptId);
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      notice = "В зачёте попытка №" + attempt.attemptNumber + " · " + names.name(student);
      await list.refresh();
    } finally {
      saving = false;
    }
  }
</script>

<ConfirmAction bind:this={confirmation} />
<section class="desk stack">
  {#if list.error}
    <div role="alert" class="line error">
      {list.error}
      {#if sheet}Показаны последние данные.{/if}<button onclick={() => list.refresh()}>Повторить</button>
    </div>
  {/if}
  {#if names.directory.error}
    <div class="line error" role="alert">
      {names.directory.error}<button onclick={names.retry}>Повторить загрузку имён</button>
    </div>
  {/if}
  {#if selectedId}
    {#key selectedId}
      <Grading
        {sessionId}
        {token}
        attemptId={selectedId}
        {queue}
        {attempts}
        bind:studentId={activeStudent}
        name={names.name(activeStudent)}
        saved={saveAndContinue}
      />
    {/key}
  {:else if sheet}
    <header class="spread">
      <div>
        <h1>Ведомость</h1>
        <p class="quiet break">{sheet.sessionName}{sheet.finalized ? " · все сдачи учтены" : ""}</p>
      </div>
      {#if queue.length}
        <button class="primary" onclick={() => open(queue[0])}>Проверить работы · {queue.length}</button>
      {/if}
    </header>
    <div class="tools">
      <input
        type="search"
        aria-label="Найти студента"
        placeholder="ФИО или группа"
        value={query}
        oninput={(event) => filterBy("q", event.currentTarget.value)}
      />
      <select
        aria-label="Статус работы"
        value={filter}
        onchange={(event) => filterBy("status", event.currentTarget.value)}
      >
        <option value="">Все статусы</option>
        <option value="Pending">На проверке</option>
        <option value="Graded">Проверено</option>
        <option value="NotTaken">Не сдано</option>
      </select>
      <span class="quiet" role="status">Студентов · {filtered.length} из {people.length}</span>
    </div>
    {#if notice}<p class="notice" role="status">{notice}</p>{/if}
    {#if error}<p class="error" role="alert">{error}</p>{/if}
    <div>
      <div class="columns labels" aria-hidden="true">
        <span>Студент</span><span>Статус</span><span>Итог</span><span>Попытки</span>
      </div>
      <ul class="rows">
        {#each visible as { item, name } (item.studentId)}
          {@const state = status(item)}
          {@const multiple = item.attempts.length > 1}
          {@const shown = expanded.includes(item.studentId)}
          {@const selected = item.attempts.find((a) => a.attemptId === item.selectedAttemptId)}
          {@const target = pending(item)[0] ?? selected ?? item.attempts[0]}
          <li>
            <div class="columns">
              <div class="name">
                <strong>{name}</strong>
                <small>{item.groupId ?? ""}</small>
              </div>
              <div>
                <StatusLabel tone={state === "Pending" ? "pending" : state === "Graded" ? "complete" : "neutral"}
                  >{statuses[state] ?? state}</StatusLabel
                >
              </div>
              <div class="total">
                <strong class="numeric">{item.grade ? points(item.grade) : "—"}</strong>
                {#if selected}<small>В зачёте №{selected.attemptNumber}{item.overridden ? " · вручную" : ""}</small
                  >{/if}
              </div>
              <div class="line actions">
                {#if target}
                  <button id={item.studentId} onclick={() => open(target.attemptId, item.studentId)}
                    >{state === "Pending" ? "Проверить" : "Ответы"} №{target.attemptNumber ?? "—"}</button
                  >
                  {#if multiple}
                    <button
                      class="more"
                      aria-expanded={shown}
                      aria-label={"Попытки · " + item.attempts.length + " · " + name}
                      onclick={() =>
                        (expanded = shown
                          ? expanded.filter((id) => id !== item.studentId)
                          : [...expanded, item.studentId])}
                    >
                      Все ({item.attempts.length}) <Icon data={shown ? ArrowUp01Icon : ArrowDown01Icon} size={16} />
                    </button>
                  {/if}
                {:else}<small>Нет сданных попыток</small>{/if}
              </div>
            </div>
            {#if multiple && shown}
              <div class="detail">
                {#each item.attempts as attempt (attempt.attemptId)}
                  <div class="line">
                    <button onclick={() => open(attempt.attemptId, item.studentId)}
                      >Попытка №{attempt.attemptNumber ?? "—"}</button
                    >
                    <span class="numeric">{attempt.grade ? points(attempt.grade) : "На проверке"}</span>
                    {#if attempt.attemptId === item.selectedAttemptId}
                      <strong><Icon data={CheckmarkCircle02Icon} size={18} />В зачёте</strong>
                    {:else if attempt.grade}
                      <button disabled={saving} onclick={() => select(item.studentId, attempt)}
                        >Выбрать для итога</button
                      >
                    {:else}
                      <small>Выбор после проверки</small>
                    {/if}
                  </div>
                {/each}
              </div>
            {/if}
          </li>
        {:else}
          <li class="quiet">
            {!people.length
              ? "Список участников пока пуст."
              : names.directory.loading
                ? "Загружаем имена…"
                : "Нет студентов по этим условиям."}
          </li>
        {/each}
      </ul>
    </div>
    <PageControls {page} {pages} label="Страницы ведомости" change={(value) => void changeQuery("p", String(value))} />
  {:else if !list.error}<p role="status">Загрузка ведомости…</p>{/if}
</section>

<style>
  .desk {
    container-type: inline-size;
    grid-template-columns: minmax(0, 1fr);
  }
  header p {
    margin-top: 0.375rem;
  }
  .tools {
    display: grid;
    grid-template-columns: minmax(0, 22rem) 12rem auto;
    gap: 0.75rem;
    align-items: center;
  }
  .tools span {
    justify-self: end;
  }
  .columns {
    display: grid;
    grid-template-columns: minmax(0, 1fr) 9rem 10rem 16rem;
    gap: 0.75rem;
    align-items: center;
    overflow-wrap: anywhere;
  }
  .labels {
    color: var(--muted);
    font-weight: 550;
    font-size: 0.875rem;
    border-bottom: 1px solid var(--border);
    padding-block: 0.5rem;
  }
  .name,
  .total {
    display: grid;
    gap: 0.25rem;
  }
  .name strong {
    font-weight: 550;
  }
  .actions {
    gap: 0.375rem;
  }
  button {
    min-height: 2.625rem;
  }
  .more {
    padding-inline: 0.625rem;
    gap: 0.25rem;
  }
  .detail {
    padding: 0.75rem;
    margin-top: 1rem;
    background: var(--editor-surface);
    border-radius: var(--radius-large);
    display: grid;
    gap: 0.5rem;
  }
  .detail strong {
    display: inline-flex;
    align-items: center;
    gap: 0.375rem;
    color: var(--success);
    font-size: 0.875rem;
  }
  .detail .numeric {
    min-width: 7rem;
  }
  @container (width<51rem) {
    .labels {
      display: none;
    }
    .columns {
      grid-template-columns: minmax(0, 1fr) auto;
    }
    .columns > :nth-child(2) {
      justify-self: end;
    }
    .tools {
      grid-template-columns: minmax(0, 1fr) auto;
    }
    .tools span {
      justify-self: start;
      grid-column: 1/-1;
    }
    .detail .line + .line {
      border-top: 1px solid var(--border);
      padding-top: 0.5rem;
    }
  }
  @container (width<34rem) {
    .tools {
      gap: 0.5rem;
    }
    .tools input,
    .tools select {
      padding-inline: 0.5rem;
    }
    h1 {
      font-size: 1.5rem;
    }
    .columns {
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    }
    .columns > :nth-child(2) {
      justify-self: start;
    }
    .name,
    .actions {
      grid-column: 1/-1;
    }
    .total {
      justify-items: end;
    }
    .total strong::before {
      content: "Итог · ";
      color: var(--muted);
      font-weight: 500;
      font-size: 0.875rem;
    }
    .actions button {
      flex-grow: 1;
    }
    .detail .line {
      gap: 0.5rem;
    }
  }
  @container (width<21rem) {
    .tools {
      grid-template-columns: minmax(0, 1fr);
    }
  }
</style>
