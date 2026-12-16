<script lang="ts">
  import { Cancel01Icon, Search01Icon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";

  let {
    id,
    placeholder,
    query,
    change,
    focusResults,
    disabled = false
  }: {
    id: string;
    placeholder: string;
    query: string;
    change: (value: string) => void;
    focusResults?: () => void;
    disabled?: boolean;
  } = $props();
  let input: HTMLInputElement;

  function clear() {
    change("");
    input.focus();
  }
  function keydown(event: KeyboardEvent) {
    if (event.key === "Enter") event.preventDefault();
    if (event.key === "ArrowDown" && focusResults) {
      event.preventDefault();
      focusResults();
    }
    if (event.key === "Escape" && query) {
      event.preventDefault();
      clear();
    }
  }
</script>

<div class="field">
  <span><Icon data={Search01Icon} size={20} strokeWidth={1.5} /></span>
  <input
    {id}
    bind:this={input}
    type="search"
    aria-label={placeholder}
    {placeholder}
    {disabled}
    maxlength="300"
    autocomplete="off"
    value={query}
    oninput={(event) => change(event.currentTarget.value)}
    onkeydown={keydown}
  />
  {#if query}
    <button type="button" aria-label="Очистить поиск" title="Очистить поиск" {disabled} onclick={clear}>
      <Icon data={Cancel01Icon} size={18} />
    </button>
  {/if}
</div>

<style>
  .field {
    position: relative;
  }
  .field input {
    min-height: 2.625rem;
    padding: 0.5rem 2.75rem;
  }
  .field input::-webkit-search-cancel-button {
    display: none;
  }
  span,
  button {
    position: absolute;
    top: 50%;
    translate: 0 -50%;
    display: grid;
    color: var(--muted);
  }
  span {
    left: 0.875rem;
    pointer-events: none;
  }
  button {
    right: 0.375rem;
    width: 2rem;
    min-height: 2rem;
    padding: 0;
    border: none;
  }
  button:hover {
    color: var(--primary);
  }
</style>
