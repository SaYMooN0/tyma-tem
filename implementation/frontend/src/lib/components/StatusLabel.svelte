<script lang="ts">
  import type { Snippet } from "svelte";
  let { tone = "neutral", children }: { tone?: "neutral" | "active" | "pending" | "complete"; children: Snippet } =
    $props();
</script>

<span class={tone}>{@render children()}</span>

<style>
  span {
    display: inline-flex;
    width: fit-content;
    align-items: center;
    padding: 0.25rem 0.55rem;
    color: var(--muted);
    background: color-mix(in srgb, currentColor 8%, white);
    border-radius: var(--radius);
    font-size: 0.875rem;
    line-height: 1.35;
    font-weight: 600;
    overflow-wrap: anywhere;
  }
  .active {
    color: var(--primary);
  }
  .pending {
    color: var(--warning);
  }
  .complete {
    color: var(--success);
  }
</style>
