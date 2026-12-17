<script lang="ts">
  import { onMount } from "svelte";
  import { clearExpiredEdits } from "$lib/ts/recovery";
  import { navigating, page } from "$app/state";
  import type { LayoutProps } from "./$types";
  import sprites from "$lib/icons/ui-icons.svg?raw";
  import Sidebar from "./_c_layout/Sidebar.svelte";
  import { Toaster } from "svelte-sonner";
  import "../app.css";
  let { children, data }: LayoutProps = $props();
  onMount(clearExpiredEdits);
  const titles: Record<string, string> = {
    "/tests": "Мои тесты",
    "/tests/[testId]": "Опубликованный тест",
    "/drafts": "Черновики",
    "/drafts/new": "Новый тест",
    "/catalog": "Каталог",
    "/sessions": "Сессии",
    "/assignments": "Мои сессии",
    "/history": "Результаты",
    "/archive": "Архив"
  };
  const title = $derived(titles[page.route.id ?? ""]);
  const live = $derived(page.route.id === "/sessions/[sessionId]");
</script>

<svelte:head>
  {#if title}<title>{title} · tthack</title>{/if}
</svelte:head>
<Toaster
  position="bottom-right"
  duration={3500}
  offset={live ? { bottom: "6.5rem" } : undefined}
  mobileOffset={live ? { bottom: "10rem" } : undefined}
/>
<div hidden aria-hidden="true">{@html sprites}</div>
{#if navigating.to}<div role="status" class="progress">Загрузка…</div>{/if}
{#if data.account}
  <div class="workspace">
    <Sidebar account={data.account} />
    <main>{@render children()}</main>
  </div>
{:else}
  <main class="guest">{@render children()}</main>
{/if}

<style>
  .workspace {
    --workspace-height: 100dvh;
    display: grid;
    grid-template-columns: 14rem minmax(0, 1fr);
    min-height: 100dvh;
  }
  main {
    --page-padding: 1.5rem;
    min-width: 0;
    padding: var(--page-padding);
  }
  @media (width < 48rem) {
    .workspace {
      --menu-height: 2.75rem;
      --workspace-height: calc(100dvh - var(--menu-height));
      grid-template-columns: minmax(0, 1fr);
      grid-template-rows: var(--menu-height) 1fr;
    }
    main {
      --page-padding: 0.75rem;
    }
  }
  .guest {
    padding: 0;
    min-height: 100dvh;
  }
  .progress {
    position: fixed;
    top: 0.75rem;
    right: 0.75rem;
    z-index: 10;
    background: var(--surface);
    color: var(--primary);
  }
</style>
