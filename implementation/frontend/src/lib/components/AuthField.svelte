<script lang="ts">
  import Icon from "./Icon.svelte";
  import { ViewIcon, ViewOffIcon } from "$lib/icons/ui";

  interface Props {
    name: string;
    label: string;
    icon?: string;
    value: string;
    error?: string;
    secret?: boolean;
    autocomplete?: HTMLInputElement["autocomplete"];
    placeholder?: string;
    format?: (text: string) => string;
  }
  let {
    name,
    label,
    icon,
    value = $bindable(),
    error,
    secret = false,
    autocomplete = "off",
    placeholder = " ",
    format
  }: Props = $props();
  let visible = $state(false);
  const id = $derived("auth-" + name);

  function handleInput(event: Event & { currentTarget: HTMLInputElement }) {
    const input = event.currentTarget;
    if (!format) {
      value = input.value;
      return;
    }
    const caret = input.selectionStart ?? input.value.length;
    const position = format(input.value.slice(0, caret)).length;
    value = format(input.value);
    input.value = value;
    input.setSelectionRange(position, position);
  }
</script>

<div class="field" class:invalid={!!error}>
  <div class="control">
    <input
      {id}
      {name}
      {autocomplete}
      {placeholder}
      type={secret && !visible ? "password" : "text"}
      required
      spellcheck="false"
      class:secret
      aria-invalid={!!error}
      aria-describedby={error ? id + "-error" : undefined}
      oninput={handleInput}
      {value}
    />
    <label for={id}>
      {#if icon}<Icon data={icon} size={20} strokeWidth={1.5} />{/if}
      {label}
    </label>
    {#if secret}
      <button
        type="button"
        aria-label={(visible ? "Скрыть " : "Показать ") + label.toLowerCase()}
        onclick={() => (visible = !visible)}
      >
        <Icon data={visible ? ViewOffIcon : ViewIcon} size={21} strokeWidth={1.6} />
      </button>
    {/if}
  </div>
  <div class="message" aria-live="polite">
    <small id={id + "-error"}>{error ?? ""}</small>
  </div>
</div>

<style>
  .field {
    --fill: var(--surface);
    --active: var(--primary);
  }
  .invalid {
    --fill: color-mix(in srgb, var(--danger) 3%, var(--surface));
    --active: var(--danger);
  }
  .control {
    position: relative;
  }
  .control input {
    height: 3.375rem;
    --inset: 1rem;
    padding: 0 var(--inset);
    border-radius: 0.75rem;
    background: var(--fill);
    outline: none;
  }
  input.secret {
    padding-right: calc(var(--inset) + 2.25rem);
  }
  input::placeholder {
    color: transparent;
  }
  input:focus::placeholder {
    color: color-mix(in srgb, var(--muted) 70%, white);
  }
  input:hover {
    border-color: var(--muted);
  }
  input:focus,
  input:not(:placeholder-shown),
  .invalid input {
    border-color: var(--active);
  }
  .control input:focus {
    --inset: calc(1rem - 1px);
    border-width: 2px;
  }
  input:autofill {
    box-shadow: inset 0 0 0 1000px var(--fill);
  }
  label {
    position: absolute;
    top: 50%;
    left: 0.8125rem;
    transform: translateY(-50%);
    display: flex;
    align-items: center;
    gap: 0.375rem;
    padding: 0 0.25rem;
    border-radius: 0.375rem;
    color: var(--muted);
    font-size: 1rem;
    line-height: 1;
    font-weight: 450;
    pointer-events: none;
  }
  input:focus + label,
  input:not(:placeholder-shown) + label {
    top: 0;
    font-size: 0.875rem;
    color: var(--active);
    background: var(--fill);
  }
  .invalid label {
    color: var(--danger);
  }
  button {
    position: absolute;
    inset: 0 0.375rem 0 auto;
    margin: auto;
    height: 2.5rem;
    width: 2.5rem;
    padding: 0;
    color: var(--muted);
    border: 0;
    background: transparent;
  }
  button:hover {
    color: var(--primary);
  }
  .message {
    min-height: 1.375rem;
    padding: 0.25rem 0.5rem 0;
    opacity: 0;
  }
  small {
    display: block;
    font-size: 0.8125rem;
    line-height: 1.125rem;
    color: var(--danger);
  }
  .invalid .message {
    opacity: 1;
  }
  @media (prefers-reduced-motion: no-preference) {
    input {
      transition:
        border-color var(--motion-color),
        background var(--motion-color);
    }
    label {
      transition:
        top var(--motion-move),
        font-size var(--motion-move),
        color var(--motion-color),
        background var(--motion-color);
    }
    .message {
      transition: opacity var(--motion-color);
    }
  }
</style>
