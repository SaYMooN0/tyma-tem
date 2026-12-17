<script lang="ts">
  let {
    saving,
    disabled = false,
    onclick,
    label = "Сохранить"
  }: { saving: boolean; disabled?: boolean; onclick: () => void; label?: string } = $props();
</script>

<button
  class="primary"
  type="button"
  disabled={saving || disabled}
  aria-busy={saving}
  aria-label={saving ? "Сохранение" : label}
  {onclick}
>
  <span class:hidden={saving}>{label}</span>
  {#if saving}<span class="loader"></span>{/if}
</button>

<style>
  button {
    position: relative;
  }
  .hidden {
    visibility: hidden;
  }
  .loader {
    position: absolute;
    width: 1.125rem;
    height: 1.125rem;
    border-radius: 50%;
    border: 0.125rem solid var(--surface);
    border-right-color: transparent;
  }
  @media (prefers-reduced-motion: no-preference) {
    .loader {
      animation: rotate 700ms linear infinite;
    }
    @keyframes rotate {
      to {
        transform: rotate(1turn);
      }
    }
  }
</style>
