<script lang="ts">
  import { tick } from "svelte";
  import { page } from "$app/state";
  import { goto, invalidateAll } from "$app/navigation";
  import type { ScheduleItem } from "$lib/ts/schedule";
  import type { Identity } from "$lib/ts/backend/identity";
  import { localTime } from "$lib/api";
  import { parseInvitation } from "$lib/managed";
  import { attempts } from "$lib/ts/test-activity";
  import type { SessionActivity } from "$lib/ts/backend/test-taking";
  import { objectLink, changeQuery, backTo } from "$lib/ts/navigation";
  import { modes, labels, sessionGroup } from "$lib/ts/schedule";
  import JoinManaged from "./JoinManaged.svelte";
  import StudentAction from "./StudentAction.svelte";
  import PageTabs from "./PageTabs.svelte";
  import Icon from "./Icon.svelte";
  import {
    ReloadIcon,
    Add01Icon,
    LeftToRightListBulletIcon,
    PlayIcon,
    Calendar03Icon,
    Task01Icon,
    CheckmarkCircle02Icon
  } from "$lib/icons/ui";
  let { data }: { data: { account: Identity; items: ScheduleItem[]; activity?: SessionActivity[] } } = $props();
  const teacher = $derived(data.account.user.role === "Teacher");
  const invitation = $derived(parseInvitation(new URL(page.url.href)));
  const group = $derived(page.url.searchParams.get("view") ?? "all");
  const query = $derived(teacher ? (page.url.searchParams.get("q") ?? "") : "");
  const testId = $derived(teacher ? page.url.searchParams.get("testId") : null);
  const showingResults = $derived(!!testId && group === "results");
  const activity = $derived(new Map(data.activity?.map((a) => [a.sessionId, a.attempts])));
  const back = $derived(backTo("/tests", "/catalog", "/archive"));
  function tab(key: string) {
    const params = new URLSearchParams(page.url.search);
    if (!teacher) params.delete("q");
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
  const items = $derived(
    data.items.filter(
      (s) =>
        (showingResults
          ? (activity.get(s.sessionId) ?? 0) > 0
          : group === "finished"
            ? s.status === "Finished"
            : group === "all" || sessionGroup(s) === group) &&
        (s.name + " " + (s.testName ?? "")).toLowerCase().includes(query.toLowerCase())
    )
  );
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

<div class="stack" class:student={!teacher}>
  {#if testId}<div class="line">
      <a href={back}>{back.startsWith("/archive") ? "Архив" : back.startsWith("/catalog") ? "Каталог" : "Мои тесты"}</a>
      <span class="quiet">{data.items[0]?.testName ?? "Выбранный тест"}</span><a href="/sessions">Снять фильтр</a>
    </div>{/if}
  <div class="spread">
    <h1>{showingResults ? "Результаты теста" : "Сессии"}</h1>
    <div class="line">
      <button onclick={() => invalidateAll()}><Icon data={ReloadIcon} />Обновить</button>{#if teacher && !testId}<a
          class="button primary"
          href={objectLink("/sessions/new")}><Icon data={Add01Icon} />Назначить тест</a
        >{/if}
    </div>
  </div>
  <PageTabs label="Сессии" items={sections} current={group}>
    {#snippet trailing()}
      {#if teacher}
        <input
          type="search"
          aria-label="Найти сессию"
          placeholder="Поиск по названию"
          value={query}
          oninput={(event) => void changeQuery("q", event.currentTarget.value)}
        />
      {:else}
        {#key invitation && invitation.sessionId + invitation.code}
          <JoinManaged
            token={data.account.token}
            {invitation}
            joined={(id) => goto("/sessions/" + id, { replace: true })}
            {dismissInvitation}
          />
        {/key}
      {/if}
    {/snippet}
  </PageTabs>
  <ul class="rows">
    {#each items as item (item.sessionId)}
      {@const url = objectLink("/sessions/" + item.sessionId + (showingResults ? "/results" : ""))}
      <li>
        <div class="object">
          <a href={url}>{item.name}</a><small>{item.testName ?? ""}</small>
        </div>
        <div>
          <strong
            >{showingResults
              ? attempts(activity.get(item.sessionId) ?? 0)
              : (labels[item.status] ?? item.status)}</strong
          ><small>{modes[item.navigation ?? ""] ?? ""}</small>
        </div>
        <div>
          {item.startsAt ? localTime(item.startsAt) : "Запуск вручную"}<small
            >{item.endsAt ? "До " + localTime(item.endsAt) : "Завершение вручную"}</small
          >
        </div>
        <div class="line">
          {#if teacher}
            {#if !showingResults && sessionGroup(item) !== "past"}<a class="button" href={url}>Провести</a>{/if}
            <a href={objectLink("/sessions/" + item.sessionId + "/results")}>Ведомость</a>
          {:else}<StudentAction session={item} {url} />{/if}
        </div>
      </li>
    {:else}<li class="quiet">
        {query ? "Сессии не найдены." : showingResults ? "Тест ещё не проходили." : "В этом разделе пока нет сессий."}
      </li>{/each}
  </ul>
</div>

<style>
  .student {
    container-type: inline-size;
  }
  input[type="search"] {
    width: 20rem;
  }
  li {
    display: grid;
    grid-template-columns: minmax(0, 2fr) minmax(10rem, 1fr) minmax(12rem, 1fr) minmax(13rem, auto);
    align-items: center;
    gap: 1rem;
  }
  .object {
    min-width: 0;
    overflow-wrap: anywhere;
  }
  .object a {
    font-weight: 650;
    color: var(--text);
    text-decoration: none;
  }
  .object a:hover {
    text-decoration: underline;
  }
  small {
    display: block;
    margin-top: 0.25rem;
  }
  li .line {
    justify-content: end;
  }
  @container (43rem < width <= 55rem) {
    .student li {
      grid-template-columns: minmax(0, 1fr) 10rem 12rem 11rem;
    }
  }
  @media (max-width: 60rem) {
    li {
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    }
  }
  @media (max-width: 35rem) {
    li {
      grid-template-columns: minmax(0, 1fr);
    }
    li .line {
      justify-content: start;
    }
  }
  .student li.quiet {
    display: block;
  }
  @container (width < 34rem) {
    .student li {
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 0.75rem;
    }
    .student .object,
    .student li .line {
      grid-column: 1 / -1;
    }
    .student li .line {
      justify-content: space-between;
    }
  }
</style>
