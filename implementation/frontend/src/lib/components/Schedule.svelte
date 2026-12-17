<script lang="ts">
  import { tick } from "svelte";
  import { page } from "$app/state";
  import { goto } from "$app/navigation";
  import type { Identity } from "$lib/ts/backend/identity";
  import { parseInvitation } from "$lib/managed";
  import { attempts } from "$lib/ts/test-activity";
  import { objectLink, changeQuery, backTo } from "$lib/ts/navigation";
  import { LiveList } from "$lib/ts/live-list.svelte";
  import { modes, labels, sessionGroup, readSchedule, type ScheduleItem } from "$lib/ts/schedule";
  import JoinManaged from "./JoinManaged.svelte";
  import StudentAction from "./StudentAction.svelte";
  import PageTabs from "./PageTabs.svelte";
  import StatusLabel from "./StatusLabel.svelte";
  import Icon from "./Icon.svelte";
  import {
    Add01Icon,
    LeftToRightListBulletIcon,
    PlayIcon,
    Calendar03Icon,
    Task01Icon,
    CheckmarkCircle02Icon,
    Search01Icon
  } from "$lib/icons/ui";

  let { data }: { data: { account: Identity } } = $props();
  const teacher = $derived(data.account.user.role === "Teacher");
  const invitation = $derived(parseInvitation(new URL(page.url.href)));
  const group = $derived(page.url.searchParams.get("view") ?? "all");
  const query = $derived(page.url.searchParams.get("q") ?? "");
  const testId = $derived(teacher ? page.url.searchParams.get("testId") : null);
  const showingResults = $derived(!!testId && group === "results");
  const back = $derived(backTo("/tests", "/catalog", "/archive"));
  const list = $derived.by(() => {
    const id = testId,
      account = data.account;
    return new LiveList<ScheduleItem>((signal) => readSchedule(account, id, signal), 12000);
  });
  $effect(() => list.start());

  const time = new Intl.DateTimeFormat("ru", {
    day: "numeric",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit"
  });
  function when(date: string) {
    return time.format(new Date(date));
  }
  function tab(key: string) {
    const params = new URLSearchParams(page.url.search);
    params.set("view", key);
    return "?" + params;
  }
  async function dismissInvitation() {
    const url = new URL(page.url.href);
    url.searchParams.delete("code");
    url.searchParams.delete("sessionId");
    await goto(url, { replace: true, reset: false });
    await tick();
    document.getElementById("session-code")?.focus();
  }
  function priority(item: ScheduleItem) {
    return item.runtime?.activeAttemptId
      ? 0
      : sessionGroup(item) === "live"
        ? 1
        : sessionGroup(item) === "planned"
          ? 2
          : 3;
  }
  function order(item: ScheduleItem) {
    if (sessionGroup(item) === "past") return -Date.parse(item.finishedAt || item.endsAt || item.startsAt || "") || 0;
    const at = sessionGroup(item) === "live" ? item.endsAt : item.startsAt;
    return at ? Date.parse(at) : Infinity;
  }
  const items = $derived.by(() => {
    const words = query.trim().toLocaleLowerCase("ru").split(/\s+/);
    return list.items
      ?.filter((s) => {
        const text = [s.name, s.testName, ...(s.groupIds ?? [])].join(" ").toLocaleLowerCase("ru");
        return (
          (showingResults
            ? !!s.attempts
            : group === "finished"
              ? s.status === "Finished"
              : group === "all" || sessionGroup(s) === group) && words.every((word) => text.includes(word))
        );
      })
      .sort((a, b) => priority(a) - priority(b) || order(a) - order(b) || a.name.localeCompare(b.name, "ru"));
  });
  const sections = $derived(
    [
      { key: "all", title: "Все", icon: LeftToRightListBulletIcon },
      { key: "live", title: "Текущие", icon: PlayIcon },
      { key: "planned", title: "Предстоящие", icon: Calendar03Icon },
      { key: testId ? "finished" : "past", title: "Завершённые", icon: CheckmarkCircle02Icon },
      ...(testId ? [{ key: "results", title: "Результаты", icon: Task01Icon }] : [])
    ].map((item) => ({ ...item, href: tab(item.key) }))
  );
</script>

<div class="stack schedule">
  {#if testId}<div class="line break">
      <a href={back}>{back.startsWith("/archive") ? "Архив" : back.startsWith("/catalog") ? "Каталог" : "Мои тесты"}</a>
      <span class="quiet">{list.items?.[0]?.testName ?? "Выбранный тест"}</span><a href="/sessions">Снять фильтр</a>
    </div>{/if}
  <div class="spread">
    <h1>{showingResults ? "Результаты теста" : "Сессии"}</h1>
    {#if teacher && !testId}
      <a class="button primary" href={objectLink("/sessions/new")}><Icon data={Add01Icon} />Назначить тест</a>
    {:else if !teacher}
      {#key invitation && invitation.sessionId + invitation.code}
        <JoinManaged
          token={data.account.token}
          {invitation}
          joined={(id) => goto("/sessions/" + id, { replace: true })}
          {dismissInvitation}
        />
      {/key}
    {/if}
  </div>
  <PageTabs label="Сессии" items={sections} current={group}>
    {#snippet trailing()}
      <div class="search">
        <Icon data={Search01Icon} />
        <input
          type="search"
          aria-label="Найти сессию"
          placeholder={teacher ? "Сессия, тест или группа" : "Сессия или тест"}
          value={query}
          oninput={(event) => void changeQuery("q", event.currentTarget.value)}
        />
      </div>
    {/snippet}
  </PageTabs>
  {#if list.error}
    <p class="error line" role="alert">
      {list.error}
      {#if items}Показаны последние данные.{/if}
      <button onclick={() => list.refresh()}>Повторить</button>
    </p>
  {/if}
  {#if items}
    <ul class="rows">
      {#each items as item (item.sessionId)}
        {@const state = sessionGroup(item)}
        {@const base = "/sessions/" + item.sessionId}
        {@const url = objectLink(base + (showingResults ? "/results" : ""))}
        <li>
          <div class="object">
            <a href={url}>{item.name}</a>
            {#if item.testName && item.testName !== item.name}<small>{item.testName}</small>{/if}
            {#if teacher && item.groupIds?.length}<small
                >{item.groupIds.slice(0, 2).join(" · ")}{item.groupIds.length > 2
                  ? " и ещё " + (item.groupIds.length - 2)
                  : ""}</small
              >{/if}
          </div>
          <div>
            <StatusLabel
              tone={item.unavailable || item.status === "Paused"
                ? "pending"
                : state === "live"
                  ? "complete"
                  : state === "planned"
                    ? "active"
                    : "neutral"}
            >
              {item.unavailable
                ? "Уточняем статус"
                : item.runtime?.activeAttemptId
                  ? "Вы проходите"
                  : state === "planned" && !item.startsAt
                    ? "Назначена"
                    : (labels[item.status] ?? item.status)}
            </StatusLabel>
            <small>{modes[item.navigation ?? ""] ?? ""}</small>
          </div>
          <div class="dates">
            {#if item.finishedAt}Завершена {when(item.finishedAt)}
            {:else if item.status === "Cancelled"}Проведение отменено
            {:else}
              {#if item.startsAt}<span>С {when(item.startsAt)}</span>
              {:else if state === "planned"}<span>Старт вручную</span>{/if}
              <span>{item.endsAt ? "До " + when(item.endsAt) : "Завершает преподаватель"}</span>
            {/if}
          </div>
          <div class="actions line">
            {#if teacher}
              {#if !showingResults && state !== "past"}<a class="button" class:primary={state === "live"} href={url}
                  >Провести</a
                >{/if}
              <a class="button" href={objectLink(base + "/results")}>Ведомость</a>
              {#if showingResults || item.attempts}<small>{attempts(item.attempts ?? 0)}</small>{/if}
            {:else}<StudentAction session={item} {url} />{/if}
          </div>
        </li>
      {:else}
        <li class="quiet">
          {query ? "Сессии не найдены." : showingResults ? "Тест ещё не проходили." : "В этом разделе пока нет сессий."}
          {#if query}<button onclick={() => changeQuery("q", null)}>Очистить поиск</button>{/if}
        </li>
      {/each}
    </ul>
  {:else if !list.error}<p role="status">Загружаем сессии…</p>{/if}
</div>

<style>
  .schedule {
    container-type: inline-size;
    grid-template-columns: minmax(0, 1fr);
  }
  @container (width<30rem) {
    .schedule .search {
      width: 100cqi;
    }
  }
  .search {
    position: relative;
    width: min(19rem, 100cqi);
    color: var(--muted);
  }
  .search :global(svg) {
    position: absolute;
    left: 0.75rem;
    top: 50%;
    transform: translateY(-50%);
  }
  .search input {
    padding-left: 2.5rem;
  }
  li {
    display: grid;
    grid-template-columns: minmax(0, 2fr) minmax(9rem, 1fr) minmax(10rem, 1fr) 15rem;
    align-items: center;
    gap: 1rem;
    overflow-wrap: anywhere;
  }
  li.quiet {
    display: flex;
    flex-wrap: wrap;
  }
  .object a {
    font-weight: 650;
    color: var(--text);
    text-decoration: none;
  }
  .object a:hover {
    color: var(--primary);
    text-decoration: underline;
  }
  small {
    display: block;
    margin-top: 0.25rem;
  }
  .dates {
    display: grid;
    gap: 0.25rem;
    font-size: 0.875rem;
  }
  .dates span + span {
    color: var(--muted);
  }
  .actions {
    justify-content: end;
    gap: 0.5rem;
  }
  .actions small {
    flex-basis: 100%;
    text-align: right;
    margin: 0;
  }
  .actions :global(.button) {
    min-height: 2.625rem;
  }
  @container (width<59rem) {
    li {
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) auto;
      gap: 0.75rem;
    }
    .object {
      grid-column: 1/-1;
    }
  }
  @container (width<40rem) {
    li {
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
      align-items: start;
    }
    .actions {
      grid-column: 1/-1;
      justify-content: space-between;
    }
    .actions small {
      text-align: left;
    }
    h1 {
      font-size: 1.5rem;
    }
  }
</style>
