<script lang="ts">
  import type { Snippet } from "svelte";
  import Icon from "./Icon.svelte";

  type Tab = { key: string; title: string; icon?: string } & (
    { href: string } | { action: () => void; disabled?: boolean; hint?: string }
  );

  let {
    label,
    items,
    current,
    trailing
  }: {
    label: string;
    items: Tab[];
    current: string;
    trailing?: Snippet;
  } = $props();
</script>

{#snippet caption(item: Tab)}
  {#if item.icon}<Icon data={item.icon} size={20} strokeWidth={1.5} />{/if}
  {item.title}
{/snippet}

<div class="bar">
  <nav aria-label={label}>
    {#each items as item (item.key)}
      {@const active = current === item.key ? "page" : undefined}
      {#if "href" in item}
        <a href={item.href} aria-current={active}>{@render caption(item)}</a>
      {:else}
        <button type="button" aria-current={active} disabled={item.disabled} onclick={item.action} title={item.hint}>
          {@render caption(item)}
        </button>
      {/if}
    {/each}
  </nav>
  {#if trailing}<div class="trailing">{@render trailing()}</div>{/if}
</div>

<style>
  .bar,
  nav,
  nav :is(a, button) {
    display: flex;
    align-items: center;
  }
  .bar {
    justify-content: space-between;
    flex-wrap: wrap;
    gap: 0 1.5rem;
    border-bottom: 1px solid var(--border);
  }
  .trailing {
    padding-bottom: 0.75rem;
    max-width: 100%;
  }
  .trailing:empty {
    display: none;
  }
  nav {
    flex-wrap: wrap;
    gap: 0 1.75rem;
    align-self: stretch;
    align-items: stretch;
  }
  nav :is(a, button) {
    position: relative;
    gap: 0.5rem;
    min-height: 2.875rem;
    padding: 0 0 0.75rem;
    background: none;
    border: 0;
    border-radius: 0;
    font-size: 1rem;
    font-weight: 500;
    line-height: 1.35;
    white-space: nowrap;
    text-decoration: none;
    color: var(--muted);
  }
  nav :is(a, button):not(:disabled):hover,
  nav [aria-current] {
    background: transparent;
    color: var(--primary);
  }
  nav [aria-current]::after {
    content: "";
    position: absolute;
    inset: auto 0 -1px;
    height: 0.1875rem;
    background: var(--primary);
    border-radius: 0.25rem 0.25rem 0 0;
  }
  @media (width < 48rem) {
    .bar {
      gap: 0.25rem 0.75rem;
    }
    nav {
      gap: 0 0.875rem;
    }
    nav :is(a, button) {
      min-height: 2.25rem;
      padding-bottom: 0.25rem;
      font-size: 0.875rem;
    }
    nav :global(svg) {
      display: none;
    }
    .trailing {
      padding-bottom: 0.375rem;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    nav [aria-current]::after {
      animation: underline var(--motion-move);
    }
  }
  @keyframes underline {
    from {
      transform: scaleX(0);
    }
    to {
      transform: scaleX(1);
    }
  }
</style>
