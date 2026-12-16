<script lang="ts">
  import type { Snippet } from "svelte";

  import Icon from "./Icon.svelte";
  import { Cancel01Icon } from "$lib/icons/ui";

  let {
    children,
    actions,
    label,
    width = "34rem",
    onclose,
    framed = false,
    seamless = false,
    blocked = false
  }: {
    children: Snippet;
    actions?: Snippet;
    label: string;
    width?: string;
    onclose?: () => void;
    framed?: boolean;
    seamless?: boolean;
    blocked?: boolean;
  } = $props();
  let dialog: HTMLDialogElement;
  let closeButton = $state<HTMLButtonElement>();

  export function focusClose() {
    closeButton?.focus();
  }

  export function open() {
    if (!dialog.open) dialog.showModal();
  }
  export function isOpen() {
    return dialog.open;
  }
  export function close() {
    if (dialog.open) dialog.close();
  }
</script>

<dialog
  bind:this={dialog}
  class:framed={framed || !!actions}
  aria-label={label}
  style:--dialog-width={width}
  onclose={() => onclose?.()}
  oncancel={(event) => {
    if (blocked) event.preventDefault();
  }}
  onclick={(event) => {
    if (event.target === dialog && !blocked) dialog.close();
  }}
>
  <div class="content">
    {#if framed || actions}
      <header>
        <h2>{label}</h2>
        <button
          type="button"
          class="close"
          bind:this={closeButton}
          aria-label="Закрыть"
          title="Закрыть"
          disabled={blocked}
          onclick={close}><Icon data={Cancel01Icon} size={22} strokeWidth={1.75} /></button
        >
      </header>
      <div class="scroll">{@render children()}</div>
      {#if actions}<footer class:seamless>{@render actions()}</footer>{/if}
    {:else}
      {@render children()}
    {/if}
  </div>
</dialog>

<style>
  dialog {
    width: min(var(--dialog-width), calc(100vw - 2rem));
    max-height: calc(100dvh - 2rem);
    padding: 0;
    border: 0;
    background: transparent;
    overflow: visible;
    color: var(--text);
  }
  .content {
    max-height: calc(100dvh - 2rem);
    overflow: auto;
    padding: 1.5rem;
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
    background: var(--surface);
  }
  .framed .content {
    display: flex;
    flex-direction: column;
    padding: 0;
    overflow: hidden;
  }
  .framed::backdrop {
    background: color-mix(in srgb, var(--text) 42%, transparent);
  }
  header,
  footer {
    display: flex;
    align-items: center;
    gap: 0.75rem;
    padding: 1.125rem 1.5rem;
  }
  header {
    justify-content: space-between;
    padding-right: 1rem;
  }
  footer {
    justify-content: flex-end;
    border-top: 1px solid var(--border);
  }
  footer.seamless {
    border: 0;
    padding-top: 0;
  }
  .scroll {
    overflow: auto;
    padding: 0.25rem 1.5rem 1.5rem;
    scrollbar-width: thin;
  }
  .close {
    padding: 0;
    width: 2.5rem;
    min-height: 2.5rem;
    flex: none;
    border: none;
    color: var(--muted);
  }
  .close:enabled:hover {
    color: var(--primary);
  }
  dialog::backdrop {
    background: rgb(18 32 54 / 30%);
  }
  @media (max-height: 23rem) {
    .framed:has(:global(.gallery)) header,
    .framed:has(:global(.gallery)) footer {
      padding-block: 0.375rem;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    dialog[open] .content {
      animation: enter var(--motion-enter) both;
    }
    @keyframes enter {
      from {
        opacity: 0;
        transform: translateY(0.5rem);
      }
      to {
        opacity: 1;
        transform: translateY(0);
      }
    }
  }
</style>
