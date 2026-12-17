<script lang="ts">
  import { page, navigating } from "$app/state";
  import { afterNavigate } from "$app/navigation";
  import { MediaQuery } from "svelte/reactivity";
  import type { Identity } from "$lib/ts/backend/identity";
  import { home } from "$lib/ts/account";
  import Icon from "$lib/components/Icon.svelte";
  import {
    ArrowDown01Icon,
    Add01Icon,
    ArchiveIcon,
    MetricsIcon,
    Clock01Icon,
    SessionsIcon,
    TestsIcon,
    DraftsIcon,
    CatalogIcon
  } from "$lib/icons/ui";
  import Profile from "./Profile.svelte";
  import CreateDraftDialog from "$lib/components/draft/CreateDraftDialog.svelte";

  let { account }: { account: Identity } = $props();
  let createDialog = $state<{ open: () => void }>();
  const compact = new MediaQuery("(width < 48rem)");
  let menu: HTMLElement;
  function closeMenu() {
    if (menu?.matches(":popover-open")) menu.hidePopover();
  }
  afterNavigate(closeMenu);
  const teacher = $derived(account.user.role === "Teacher");
  const links = $derived([
    { href: home(account), name: "Сессии", icon: SessionsIcon },
    ...(teacher
      ? [
          { href: "/tests", name: "Мои тесты", icon: TestsIcon },
          { href: "/drafts", name: "Черновики", icon: DraftsIcon },
          { href: "/catalog", name: "Каталог", icon: CatalogIcon },
          { href: "/archive", name: "Архив", icon: ArchiveIcon },
          { href: "/metrics", name: "Метрики", icon: MetricsIcon }
        ]
      : [{ href: "/history", name: "Результаты", icon: Clock01Icon }])
  ]);
</script>

{#if compact.current}
  <div class="topbar">
    <a href={home(account)}><img src="/tthack.png" alt="" width="32" />tthack</a>
    <button popovertarget="sections">Меню<Icon data={ArrowDown01Icon} /></button>
  </div>
{/if}
<aside id="sections" bind:this={menu} popover={compact.current ? "auto" : undefined}>
  <a class="brand" href={home(account)} aria-label="tthack · Сессии">
    <img src="/tthack.png" alt="" width="44" />
    <span>tthack</span>
  </a>
  <nav aria-label="Разделы">
    {#each links as link}
      <a href={link.href} aria-current={page.url.pathname === link.href ? "page" : undefined}>
        <Icon data={link.icon} size={22} strokeWidth={1.5} />
        <span>{link.name}</span>
      </a>
    {/each}
  </nav>
  {#if teacher}
    <button
      class="primary create"
      disabled={!!navigating.to || page.url.pathname === "/drafts/new"}
      onclick={() => {
        closeMenu();
        createDialog?.open();
      }}
    >
      <Icon data={Add01Icon} size={20} /><span>Создать тест</span>
    </button>
  {/if}
  <Profile user={account.user} />
</aside>
{#if teacher}<CreateDraftDialog bind:this={createDialog} token={account.token} />{/if}

<style>
  aside {
    --nav-hover: color-mix(in srgb, var(--text) 5%, var(--surface));
    position: sticky;
    top: 0;
    flex-direction: column;
    height: 100dvh;
    min-width: 0;
    border-right: 1px solid var(--border);
    background: var(--surface);
    font-size: 1rem;
    font-weight: 450;
  }
  aside:not([popover]),
  aside:popover-open {
    display: flex;
  }
  .topbar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    padding-inline: 0.75rem;
    border-bottom: 1px solid var(--border);
  }
  .topbar a {
    font-weight: 750;
    gap: 0.5rem;
  }
  .topbar img {
    width: 2rem;
  }
  .topbar button {
    border: 0;
    padding-inline: 0.5rem;
  }
  aside[popover] {
    position: fixed;
    inset: var(--menu-height) 0 auto auto;
    margin: 0;
    padding: 0;
    width: min(17rem, 100%);
    height: auto;
    max-height: var(--workspace-height);
    color: var(--text);
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
    box-shadow: 0 0.5rem 1.5rem rgb(0 0 0 / 10%);
  }
  aside[popover] .brand {
    display: none;
  }
  a {
    display: flex;
    align-items: center;
    gap: 0.75rem;
    color: inherit;
    text-decoration: none;
  }
  .brand {
    margin: 1.25rem;
    gap: 0.5rem;
    font-weight: 750;
    letter-spacing: -0.035em;
  }
  img {
    width: 2.75rem;
    height: auto;
  }
  nav {
    flex: 1;
    overflow-y: auto;
    padding: 0.375rem 0.5rem;
  }
  nav a {
    height: 2.5rem;
    padding: 0 0.75rem;
    border-radius: var(--radius);
  }
  nav a[aria-current] {
    color: var(--primary);
    background: var(--primary-tint);
    font-weight: 600;
  }
  nav a:hover {
    background: var(--nav-hover);
  }
  .create {
    margin: 1rem 0.75rem;
    font-size: 1rem;
    font-weight: 550;
    padding: 0.25rem 0.5rem;
  }
  @media (prefers-reduced-motion: no-preference) {
    nav a {
      transition: background-color var(--motion-color);
    }
  }
</style>
