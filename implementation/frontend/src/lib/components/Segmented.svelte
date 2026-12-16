<script lang="ts" generics="T extends string">
  import Icon from "./Icon.svelte";
  let {
    label,
    options,
    value = $bindable(),
    errorId,
    divided = false,
    disabled = false
  }: {
    label: string;
    options: readonly { value: T; label: string; icon?: string }[];
    value: T;
    errorId?: string;
    divided?: boolean;
    disabled?: boolean;
  } = $props();
  const id = $props.id();
</script>

<div class="segments" class:divided role="radiogroup" aria-label={label}>
  {#each options as option (option.value)}
    <label>
      <input
        type="radio"
        name={id}
        value={option.value}
        bind:group={value}
        data-invalid={errorId && value === option.value ? true : undefined}
        aria-describedby={errorId}
        {disabled}
      />
      <span
        >{#if option.icon}<Icon data={option.icon} size={20} strokeWidth={1.5} />{/if}{option.label}</span
      >
    </label>
  {/each}
</div>

<style>
  .segments {
    display: inline-flex;
    align-items: stretch;
    max-width: 100%;
    padding: 0.25rem;
    gap: 0.125rem;
    background: var(--editor-surface);
    border-radius: var(--radius-large);
  }
  label {
    position: relative;
    flex: auto;
  }
  label input[type="radio"] {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    opacity: 0;
    cursor: pointer;
  }
  span {
    display: flex;
    pointer-events: none;
    justify-content: center;
    align-items: center;
    gap: 0.5rem;
    text-align: center;
    padding: 0.5rem 0.875rem;
    min-height: 2.25rem;
    line-height: 1.3;
    border-radius: var(--radius);
    color: var(--muted);
    font-weight: 550;
  }
  span :global(svg) {
    flex: none;
  }
  input:enabled:hover + span {
    background: var(--primary-tint);
    color: var(--primary);
  }
  input:checked + span,
  input:checked:enabled:hover + span {
    background: var(--primary);
    color: var(--surface);
    font-weight: 600;
  }
  input:focus-visible + span {
    outline: 0.125rem solid var(--primary);
    outline-offset: 0.125rem;
  }
  input:disabled {
    cursor: default;
  }
  input:disabled + span {
    opacity: 0.6;
  }
  .divided {
    container-type: inline-size;
    gap: 0.5rem;
    width: 100%;
  }
  .divided label {
    min-width: min-content;
  }
  .divided label + label::before {
    position: absolute;
    inset: 15% auto 15% -0.25rem;
    width: 1px;
    background: var(--primary-border);
    content: "";
  }
  .divided span {
    height: 100%;
    padding-inline: 0.625rem;
    font-weight: 600;
  }
  @container (width < 27rem) {
    .divided span {
      padding-inline: 0.25rem;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    span {
      transition:
        background-color var(--motion-color),
        color var(--motion-color),
        transform var(--motion-press);
    }
    .segments:not(.divided) input:enabled:active + span {
      transform: scale(0.98);
    }
  }
</style>
