<script lang="ts">
  import { tick } from "svelte";
  import { ArrowDown01Icon, Search01Icon, CheckIcon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import type { TestCard } from "$lib/ts/backend/tests-storage";
  import { modes } from "$lib/ts/schedule";
  import { versionTime } from "./period";
  let { tests, value = $bindable(), error }: { tests: TestCard[]; value: string; error?: string } = $props();
  const id = $props.id();
  let open = $state(false);
  let query = $state("");
  let focusIndex = $state(0);
  let root: HTMLDivElement;
  let input: HTMLInputElement;
  let shown = $state(30);
  const selected = $derived(tests.find((test) => test.testId === value));
  const matches = $derived(
    tests.filter((test) => test.name.toLocaleLowerCase("ru").includes(query.trim().toLocaleLowerCase("ru")))
  );
  const active = $derived(matches[focusIndex]);
  const rows = $derived(matches.slice(0, shown));
  function show() {
    if (open) return;
    query = "";
    open = true;
    focusIndex = 0;
    shown = 30;
  }
  function choose(test: TestCard) {
    value = test.testId;
    open = false;
    input.blur();
  }
  function keydown(event: KeyboardEvent) {
    if (event.key === "Escape" && open) {
      event.preventDefault();
      open = false;
      input.select();
      return;
    }
    if (event.key === "Enter" && open) {
      event.preventDefault();
      if (active) choose(active);
      return;
    }
    if (!["ArrowUp", "ArrowDown"].includes(event.key)) return;
    event.preventDefault();
    if (!open) show();
    else
      focusIndex = Math.min(
        Math.max(0, matches.length - 1),
        Math.max(0, focusIndex + (event.key === "ArrowUp" ? -1 : 1))
      );
    shown = Math.max(shown, focusIndex + 1);
    void tick().then(() => root.querySelector('[data-active="true"]')?.scrollIntoView({ block: "nearest" }));
  }
  function outside(e: Event) {
    if (e.target instanceof Node && !root.contains(e.target)) open = false;
  }
</script>

<svelte:window onpointerdown={outside} onfocusin={outside} />
<div class="field" bind:this={root}>
  <label for="test-search">Тест</label>
  <div class="picker">
    <span class="search"><Icon data={Search01Icon} size={20} strokeWidth={1.5} /></span>
    <input
      id="test-search"
      type="text"
      role="combobox"
      autocomplete="off"
      aria-controls={id}
      aria-expanded={open}
      aria-autocomplete="list"
      aria-activedescendant={open && active ? id + "-" + focusIndex : undefined}
      bind:this={input}
      aria-invalid={!!error}
      disabled={!tests.length}
      placeholder={open ? "Поиск по названию" : "Выберите тест или начните вводить название"}
      value={open ? query : (selected?.name ?? "")}
      onfocus={show}
      onclick={show}
      onkeydown={keydown}
      oninput={(e) => {
        show();
        query = e.currentTarget.value;
        focusIndex = 0;
        shown = 30;
        root.querySelector("[role=listbox]")?.scrollTo(0, 0);
      }}
    />
    <span class="arrow" class:up={open}><Icon data={ArrowDown01Icon} strokeWidth={1.5} /></span>
    {#if open}
      <div
        class="list"
        {id}
        role="listbox"
        aria-label="Опубликованные тесты"
        onscroll={(e) => {
          const el = e.currentTarget;
          if (el.scrollTop + el.clientHeight >= el.scrollHeight - 100) shown += 30;
        }}
      >
        {#each rows as test, i (test.testId)}
          <button
            type="button"
            role="option"
            aria-selected={value === test.testId}
            id={id + "-" + i}
            data-active={focusIndex === i}
            tabindex="-1"
            onpointermove={() => (focusIndex = i)}
            onmousedown={(e) => e.preventDefault()}
            onclick={() => choose(test)}
          >
            <span>{test.name}<small>{modes[test.navigation]} · Версия от {versionTime(test.publishedAt)}</small></span>
            {#if value === test.testId}<Icon data={CheckIcon} />{/if}
          </button>
        {:else}
          <p>Тесты не найдены. Проверьте название.</p>
        {/each}
      </div>
    {/if}
  </div>
  {#if !tests.length}<a href="/drafts">Сначала опубликуйте тест в черновиках</a>
  {:else if error}<span class="field-error">{error}</span>{/if}
</div>

<style>
  .field {
    display: grid;
    gap: 0.5rem;
    font-size: 0.875rem;
  }
  .field > label {
    display: flex;
    align-items: center;
    min-height: 1.5rem;
  }
  .picker {
    position: relative;
  }
  .picker input {
    min-height: 2.625rem;
    padding: 0.5rem 2.75rem;
    text-overflow: ellipsis;
  }
  .search,
  .arrow {
    position: absolute;
    top: 50%;
    display: grid;
    transform: translateY(-50%);
    pointer-events: none;
    color: var(--muted);
  }
  .search {
    left: 0.875rem;
  }
  .arrow {
    right: 0.875rem;
  }
  .up {
    transform: translateY(-50%) rotate(180deg);
  }
  .list {
    position: absolute;
    z-index: 5;
    top: calc(100% + 0.375rem);
    left: 0;
    right: 0;
    overflow: auto;
    max-height: min(22rem, 48vh);
    padding: 0.375rem;
    border: 1px solid var(--border-strong);
    border-radius: var(--radius-large);
    background: var(--surface);
    scrollbar-width: thin;
  }
  .list button {
    display: flex;
    justify-content: space-between;
    width: 100%;
    padding: 0.625rem 0.75rem;
    text-align: left;
    border: none;
    color: var(--text);
    font-size: 1rem;
    font-weight: 550;
  }
  .list button[data-active="true"] {
    background: var(--primary-tint);
  }
  .list button[aria-selected="true"] {
    color: var(--primary);
  }
  .list button span {
    display: grid;
    gap: 0.25rem;
    overflow-wrap: anywhere;
  }
  small {
    font-weight: 400;
  }
  p {
    padding: 1rem;
    color: var(--muted);
  }
  @media (prefers-reduced-motion: no-preference) {
    .arrow {
      transition: transform var(--motion-move);
    }
    .list {
      animation: open var(--motion-move) both;
    }
    @keyframes open {
      from {
        opacity: 0;
        transform: translateY(-0.25rem);
      }
      to {
        opacity: 1;
        transform: none;
      }
    }
  }
</style>
