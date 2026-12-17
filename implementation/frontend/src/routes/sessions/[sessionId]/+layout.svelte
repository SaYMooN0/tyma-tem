<script lang="ts">
  import type { LayoutProps } from "./$types";
  import PageTabs from "$lib/components/PageTabs.svelte";
  import { PlayIcon, Task01Icon, BookOpen01Icon, Edit02Icon } from "$lib/icons/ui";
  import { page } from "$app/state";
  import { goto } from "$app/navigation";
  import { MediaQuery } from "svelte/reactivity";
  import { backTo } from "$lib/ts/navigation";
  let { data, children }: LayoutProps = $props();
  const narrow = new MediaQuery("(width < 40rem)");
  const teacher = $derived(data.account.user.role === "Teacher");
  const session = $derived(data.session);
  const link = $derived("/sessions/" + session.sessionId);
  const origin = $derived("?from=" + encodeURIComponent(backTo("/sessions")));
  const sections = $derived(
    [
      { key: link, title: "Проведение", icon: PlayIcon },
      { key: link + "/results", title: narrow.current ? "Ведомость" : "Ведомость и проверка", icon: Task01Icon },
      { key: link + "/journal", title: "Журнал", icon: BookOpen01Icon },
      ...(session.status === "Open"
        ? [{ key: link + "/edit", title: narrow.current ? "Назначение" : "Изменить назначение", icon: Edit02Icon }]
        : [])
    ].map((item) => ({ ...item, href: item.key + origin }))
  );
</script>

<div class="stack">
  {#if teacher && narrow.current}
    <nav aria-label="Сессия">
      <select
        aria-label="Раздел сессии"
        value={page.url.pathname}
        onchange={(event) => goto(event.currentTarget.value + origin)}
      >
        {#each sections as item (item.key)}
          <option value={item.key}>{item.title}</option>
        {/each}
      </select>
      <a href={backTo("/sessions")}>Все сессии</a>
    </nav>
  {:else if teacher}
    <PageTabs label="Сессия" items={sections} current={page.url.pathname}>
      {#snippet trailing()}<a href={backTo("/sessions")}>Все сессии</a>{/snippet}
    </PageTabs>
  {:else}
    <a href={backTo("/assignments")}>Все сессии</a>
  {/if}
  {#key session.sessionId}{@render children()}{/key}
</div>

<style>
  .stack:has(> :global(.live)) {
    height: calc(var(--workspace-height, 100dvh) - 2 * var(--page-padding));
    grid-template-columns: minmax(0, 1fr);
    grid-template-rows: auto minmax(0, 1fr);
  }
  nav {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    align-items: center;
    gap: 0.75rem;
  }
  @media (width < 48rem) {
    .stack {
      gap: 0.5rem;
    }
  }
</style>
