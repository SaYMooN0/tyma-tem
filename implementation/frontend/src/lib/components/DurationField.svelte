<script lang="ts">
  type Duration = { hours: string; minutes: string; remainder: number } | { minutes: string; seconds: string };
  let {
    value = $bindable(),
    errorId,
    invalidPart
  }: { value: Duration; errorId?: string; invalidPart?: "hours" | "minutes" | "seconds" } = $props();
</script>

{#snippet part(key: "hours" | "minutes" | "seconds", label: string, suffix: string, current: string)}
  <label>
    <input
      type="text"
      inputmode="numeric"
      class:total-minutes={key === "minutes" && "seconds" in value}
      placeholder="0"
      aria-label={label}
      aria-invalid={!!errorId && (!invalidPart || invalidPart === key)}
      aria-describedby={errorId}
      value={current}
      onfocus={(e) => e.currentTarget.select()}
      oninput={(e) => {
        const text = e.currentTarget.value;
        if ("hours" in value) {
          if (key !== "seconds") value = { ...value, [key]: text, remainder: 0 };
        } else if (key !== "hours") value = { ...value, [key]: text };
      }}
    />
    {suffix}
  </label>
{/snippet}
<div class="duration" class:invalid={!!errorId}>
  {#if "hours" in value}{@render part("hours", "Часы", "ч", value.hours)}{/if}
  {@render part("minutes", "Минуты", "мин", value.minutes)}
  {#if "seconds" in value}{@render part("seconds", "Секунды", "с", value.seconds)}
  {:else if value.remainder}<small>{value.remainder} с</small>{/if}
</div>

<style>
  .duration,
  label {
    display: flex;
    align-items: center;
  }
  .duration {
    gap: 0.5rem;
    min-height: 2.5rem;
    padding: 0.125rem 0.625rem 0.125rem 0.25rem;
    border: 1px solid var(--border-strong);
    border-radius: var(--radius);
    font-variant-numeric: tabular-nums;
  }
  label {
    gap: 0.125rem;
    color: var(--muted);
    font-weight: 450;
  }
  input {
    width: 2.375rem;
    min-height: 2rem;
    padding: 0.125rem;
    border: 0;
    border-radius: var(--radius-small);
    text-align: center;
  }
  .total-minutes {
    width: 3.25rem;
  }
  input:hover,
  input:focus {
    background: var(--primary-tint);
  }
  .duration:focus-within,
  .duration:hover {
    border-color: var(--primary);
  }
  .duration.invalid {
    border-color: var(--danger);
  }
  @media (prefers-reduced-motion: no-preference) {
    .duration {
      transition: border-color var(--motion-color);
    }
  }
</style>
