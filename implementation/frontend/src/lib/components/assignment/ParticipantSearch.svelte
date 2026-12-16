<script lang="ts" generics="T">
  import { onMount, tick, untrack, type Snippet } from "svelte";
  import { ParticipantDirectory, type Search } from "./participant-directory.svelte";
  import ParticipantFilter from "./ParticipantFilter.svelte";
  import PageControls from "../PageControls.svelte";

  let {
    id,
    placeholder,
    label,
    empty,
    pageSize,
    search,
    itemKey,
    children,
    grid = false,
    disabled = false
  }: {
    id: string;
    placeholder: string;
    label: string;
    empty: string;
    pageSize: number;
    search: Search<T>;
    itemKey: (item: T) => string;
    children: Snippet<[T]>;
    grid?: boolean;
    disabled?: boolean;
  } = $props();
  const directory = untrack(() => new ParticipantDirectory<T>(search, pageSize));
  const result = $derived(directory.state);
  let container: HTMLDivElement;
  let height = $state(0);
  onMount(() => {
    void directory.load(1);
    return () => directory.stop();
  });
  function filter(query: string) {
    height = container.offsetHeight;
    directory.filter(query);
  }
  function focusResults() {
    container.querySelector<HTMLElement>("li input:enabled, button:enabled")?.focus();
  }
  async function goTo(page: number) {
    const keyboard = container.querySelector("button:focus-visible");
    height = container.offsetHeight;
    await directory.load(page);
    await tick();
    if (keyboard && container?.isConnected && document.activeElement === document.body) focusResults();
  }
</script>

<div class="search">
  <ParticipantFilter {id} {placeholder} {disabled} query={directory.query} change={filter} {focusResults} />
  <div bind:this={container} style:min-height={result.stateName === "loading" && height ? height + "px" : undefined}>
    {#if result.stateName === "loaded"}
      <ul class:grid-list={grid} aria-label={label}>
        {#each result.items as item (itemKey(item))}
          <li>{@render children(item)}</li>
        {/each}
      </ul>
      {#if result.total > pageSize}
        <div class="spread">
          <small class="numeric" role="status"
            >{(directory.page - 1) * pageSize + 1}–{Math.min(directory.page * pageSize, result.total)} из {result.total}</small
          >
          <PageControls
            page={directory.page}
            pages={Math.ceil(result.total / pageSize)}
            label={"Страницы · " + label}
            change={goTo}
            busy={disabled}
          />
        </div>
      {/if}
    {:else if result.stateName === "error"}
      <div class="line error" role="alert">
        {result.message}
        <button type="button" onclick={() => goTo(directory.page)}>Повторить</button>
      </div>
    {:else if result.stateName === "empty"}
      <p class="quiet" role="status">{directory.query.trim() ? "Ничего не найдено. Измените запрос." : empty}</p>
    {:else}
      <p class="quiet" role="status">Загружаем…</p>
    {/if}
  </div>
</div>

<style>
  .search {
    display: grid;
    gap: 0.5rem;
    container-type: inline-size;
  }
  ul {
    display: grid;
    margin: 0;
    padding: 0;
    list-style: none;
  }
  li {
    min-width: 0;
  }
  ul:not(.grid-list) li + li {
    border-top: 1px solid var(--border);
  }
  .grid-list {
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 0.125rem 0.75rem;
  }
  @container (width < 45rem) {
    .grid-list {
      grid-template-columns: repeat(2, minmax(0, 1fr));
    }
  }
  @container (width < 30rem) {
    .grid-list {
      grid-template-columns: minmax(0, 1fr);
    }
  }
  .spread {
    margin-top: 0.625rem;
    font-size: 0.875rem;
  }
  p {
    padding: 0.75rem 0;
  }
</style>
