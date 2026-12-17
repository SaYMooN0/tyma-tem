<script lang="ts" generics="T extends {key:string; label:string}">
  import { tick, type Snippet } from "svelte";
  import { afterNavigate, beforeNavigate, goto } from "$app/navigation";
  import { page } from "$app/state";
  import Icon from "$lib/components/Icon.svelte";
  import { Cancel01Icon, ReloadIcon, Search01Icon } from "$lib/icons/ui";
  import ListMenu from "../ListMenu.svelte";
  import { viewUrl } from "$lib/ts/list-view";

  let {
    title,
    userId,
    total,
    count,
    loading,
    refreshing = false,
    error,
    reload,
    sort,
    options,
    emptyTitle,
    emptyText,
    children
  }: {
    title: string;
    userId: string;
    total: number;
    count: number;
    loading: boolean;
    refreshing?: boolean;
    error: string;
    reload: () => void;
    sort: T;
    options: readonly T[];
    emptyTitle: string;
    emptyText: string;
    children: Snippet;
  } = $props();
  const view = $derived(page.shallow?.url ?? page.url);
  const query = $derived(view.searchParams.get("q") ?? "");
  const known = $derived(!loading && (!error || total > 0));
  let search: HTMLInputElement;
  let restoreY = $state<number | null>(null);
  let typing = false;
  export function focusSearch() {
    search?.focus({ preventScroll: true });
  }
  async function changeView(value: string, option: T, input = false) {
    const next = viewUrl(view.href, value, option, options[0].key);
    const replace = input && typing;
    typing = input;
    restoreY = null;
    if (next.href !== view.href) await goto(next, { shallow: true, replace, reset: false });
  }
  async function clearSearch() {
    await changeView("", sort);
    await tick();
    focusSearch();
  }
  function handleSearchKey(event: KeyboardEvent) {
    if (event.key !== "Escape" || event.isComposing || !query) return;
    event.preventDefault();
    void clearSearch();
  }

  // The router may try to scroll before the skeleton has been replaced by the list.
  const scrollKey = $derived("list.scroll." + userId + view.pathname);
  beforeNavigate(({ to }) => {
    if (!to || to.url.pathname === view.pathname) return;
    try {
      sessionStorage.setItem(scrollKey, String(window.scrollY));
    } catch {
      /* Storage is optional. */
    }
  });
  afterNavigate(({ from, type }) => {
    if (type === "popstate") typing = false;
    const source = from?.url.searchParams.get("from");
    if (!source || source.split("?")[0] !== view.pathname) return;
    if (type !== "popstate" && !page.url.search && source !== view.pathname) {
      void goto(source, { shallow: true, replace: true, reset: false });
    }
    try {
      const offset = Number(sessionStorage.getItem(scrollKey));
      if (offset > 0 && Number.isFinite(offset)) restoreY = offset;
    } catch {
      /* Storage is optional. */
    }
  });
  $effect(() => {
    if (restoreY === null || !known) return;
    const y = restoreY;
    window.scrollTo(0, y);
    restoreY = null;
  });
</script>

<svelte:window
  ononline={() => {
    if (error) reload();
  }}
/>
<section aria-labelledby="list-title">
  <header>
    <div class="heading">
      <h1 id="list-title">{title}</h1>
      <span class="count" role="status"
        >{#if known}{query.trim() ? count + " из " + total : total}{/if}</span
      >
      {#if known && refreshing}<span class="spinner" role="status" aria-label="Обновление"></span>{/if}
    </div>
    <div class="tools">
      <div class="search">
        <label for="list-search" aria-label="Поиск по названию"
          ><Icon data={Search01Icon} size={19} strokeWidth={1.75} /></label
        >
        <input
          id="list-search"
          bind:this={search}
          type="search"
          aria-label="Поиск по названию"
          placeholder="Поиск по названию"
          value={query}
          oninput={(e) => changeView(e.currentTarget.value, sort, true)}
          onblur={() => (typing = false)}
          onkeydown={handleSearchKey}
        />
        {#if query}<button
            type="button"
            class="clear"
            aria-label="Очистить поиск"
            title="Очистить поиск"
            onkeydown={handleSearchKey}
            onclick={clearSearch}><Icon data={Cancel01Icon} size={17} /></button
          >{/if}
      </div>
      <ListMenu
        label={"Сортировка: " + sort.label}
        selected={sort}
        {options}
        onpick={(option) => changeView(query, option)}
      />
    </div>
  </header>

  {#if loading}
    <div class="skeleton" role="status" aria-label="Загрузка списка">
      {#each [56, 38, 47, 63, 41] as w}
        <div class="placeholder" aria-hidden="true">
          <div class="picture"></div>
          <div class="lines">
            <div style:width={w + "%"}></div>
            <div class="chips"><span></span><span></span><span></span><span></span></div>
            <div class="stamp"></div>
          </div>
        </div>
      {/each}
    </div>
  {:else}
    {#if error}
      <div class="failure" role="alert">
        <div>
          <h2>{known ? "Не удалось обновить список" : "Не удалось загрузить список"}</h2>
          <p>{error}</p>
        </div>
        <button disabled={refreshing} onclick={reload}><Icon data={ReloadIcon} size={16} />Повторить</button>
      </div>
    {/if}
    {#if known}
      {@render children()}
      {#if !total}
        <div class="empty">
          <h2>{emptyTitle}</h2>
          <p>{emptyText}</p>
          {#if query}<button onclick={clearSearch}>Очистить поиск</button>{/if}
        </div>
      {:else if !count}
        <div class="empty">
          <h2>Ничего не найдено</h2>
          <p>Попробуйте другое название или очистите поиск.</p>
          <button onclick={clearSearch}>Очистить поиск</button>
        </div>
      {/if}
    {/if}
  {/if}
</section>

<style>
  :global(html):has(#list-title) {
    scrollbar-gutter: stable;
  }
  section {
    --cover-width: 11rem;
  }
  header,
  .heading,
  .tools,
  .search,
  .failure {
    display: flex;
    align-items: center;
  }
  header {
    flex-wrap: wrap;
    gap: 1rem;
    padding-bottom: 1.125rem;
  }
  .heading {
    flex: 1 1 20rem;
    gap: 0.75rem;
    min-width: 0;
  }
  .count {
    color: var(--muted);
    font-size: 1.125rem;
    font-weight: 500;
    line-height: 1.25;
    font-variant-numeric: tabular-nums;
    white-space: nowrap;
  }
  .tools {
    --control-height: 2.75rem;
    --control-radius: 0.625rem;
    flex: 3 1 32rem;
    flex-wrap: wrap;
    gap: 0.75rem;
    min-width: 0;
    max-width: 60rem;
    font-size: 0.9375rem;
    line-height: 1.375;
  }
  .search {
    position: relative;
    flex: 1 1 15rem;
    min-width: 0;
    min-height: var(--control-height);
    border: 1px solid var(--border);
    border-radius: var(--control-radius);
    background: var(--surface);
    color: var(--muted);
    cursor: text;
  }
  .search label {
    display: flex;
    align-items: center;
    align-self: stretch;
    padding: 0 0.625rem 0 0.75rem;
    cursor: text;
  }
  .search:hover {
    border-color: var(--border-strong);
  }
  .search:focus-within {
    border-color: var(--primary);
    outline: 0.125rem solid var(--primary);
    outline-offset: -0.125rem;
  }
  .search input[type="search"] {
    flex: 1;
    align-self: stretch;
    padding: 0 2.75rem 0 0;
    border: 0;
    outline: none;
    background: transparent;
    font-size: inherit;
    appearance: none;
  }
  .search input::placeholder {
    color: var(--muted);
    opacity: 1;
  }
  input::-webkit-search-cancel-button {
    appearance: none;
  }
  button.clear {
    position: absolute;
    right: 0.375rem;
    width: 2rem;
    min-height: 2rem;
    padding: 0;
    border: 0;
    background: transparent;
    color: var(--muted);
  }
  button.clear:focus-visible {
    outline-offset: 0;
  }
  section :global(ul) {
    margin: 0;
    padding: 0;
    list-style: none;
  }
  section :global(li) {
    position: relative;
  }
  .empty,
  .failure {
    padding: 3rem 1rem;
    color: var(--muted);
  }
  .empty {
    display: grid;
    justify-items: center;
    gap: 0.5rem;
    text-align: center;
  }
  .empty button {
    margin-top: 0.5rem;
  }
  .empty h2,
  .failure h2 {
    color: var(--text);
    font-size: 1.125rem;
  }
  .failure {
    gap: 1.5rem;
    justify-content: center;
    flex-wrap: wrap;
  }
  .failure p {
    margin-top: 0.375rem;
  }
  .spinner {
    width: 1rem;
    height: 1rem;
    border: 0.125rem solid currentColor;
    border-right-color: transparent;
    border-radius: 50%;
  }
  .placeholder {
    display: flex;
    align-items: center;
    gap: 1.25rem;
    padding: 0.75rem;
  }
  .picture,
  .lines > div:not(.chips),
  .chips span {
    border-radius: var(--radius);
    background: var(--primary-tint);
  }
  .picture {
    width: var(--cover-width);
    aspect-ratio: 8/5;
  }
  .lines {
    display: grid;
    flex: 1;
    gap: 0.875rem;
  }
  .lines > div {
    height: 1.25rem;
  }
  .lines .chips {
    display: flex;
    gap: 0.5rem;
    height: 1.625rem;
  }
  .chips span {
    width: 7rem;
  }
  .chips span:nth-child(3) {
    width: 11rem;
  }
  .lines .stamp {
    height: 0.875rem;
    width: 9rem;
  }
  @media (width < 40rem) {
    section {
      --cover-width: 4rem;
    }
    section :global(li + li) {
      border-top: 1px solid var(--border);
    }
    section :global(li button.actions) {
      top: 0.75rem;
      right: 0;
      translate: none;
      width: 2.75rem;
      min-height: 2.75rem;
    }
    .lines {
      min-width: 0;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .spinner {
      animation: spin 0.75s linear infinite;
    }
    .skeleton {
      animation: fade 1.4s ease-in-out infinite alternate;
    }
    .search {
      transition: border-color var(--motion-color);
    }
    @keyframes spin {
      to {
        transform: rotate(360deg);
      }
    }
    @keyframes fade {
      to {
        opacity: 0.5;
      }
    }
  }
</style>
