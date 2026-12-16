<script lang="ts">
  let {
    label,
    checked = $bindable(),
    errorId,
    stable = false,
    disabled = false
  }: { label: string; checked: boolean; errorId?: string; stable?: boolean; disabled?: boolean } = $props();
</script>

<button
  type="button"
  role="switch"
  aria-label={label}
  aria-checked={checked}
  data-invalid={errorId ? true : undefined}
  aria-describedby={errorId}
  class:stable
  {disabled}
  onclick={() => (checked = !checked)}
>
  <span class="track"></span>{label}
</button>

<style>
  button {
    min-height: 2.5rem;
    padding: 0;
    gap: 0.75rem;
    border: none;
    background: transparent;
    color: var(--text);
    font-size: 1rem;
    font-weight: 450;
  }
  button:enabled:hover {
    color: var(--primary);
    background: transparent;
  }
  .track {
    display: flex;
    flex: none;
    width: 2.625rem;
    padding: 0.1875rem;
    background: var(--muted);
    border-radius: 2rem;
  }
  .track::before {
    width: 1.125rem;
    height: 1.125rem;
    background: var(--surface);
    content: "";
    border-radius: 50%;
  }
  [aria-checked="true"] .track {
    background: var(--primary);
  }
  button:enabled:hover:not(.stable[aria-checked="false"]) .track {
    background: var(--primary-hover);
  }
  button.stable:enabled:active {
    transform: none;
  }
  [aria-checked="true"] .track::before {
    transform: translateX(100%);
  }
  @media (prefers-reduced-motion: no-preference) {
    .track {
      transition: background-color var(--motion-color);
    }
    .track::before {
      transition: transform var(--motion-move);
    }
  }
</style>
