<script lang="ts">
  import type { Snippet } from "svelte";
  import Icon from "../Icon.svelte";
  import { CheckmarkCircle02Icon } from "$lib/icons/ui";
  import SaveButton from "./SaveButton.svelte";
  let {
    dirty,
    saving,
    pending = false,
    incomplete = false,
    failed = false,
    summary,
    save,
    review,
    tools,
    failure
  }: {
    dirty: boolean;
    saving: boolean;
    pending?: boolean;
    incomplete?: boolean;
    failed?: boolean;
    summary: string;
    save: () => void;
    review?: () => void;
    tools?: Snippet;
    failure?: Snippet;
  } = $props();
</script>

<footer>
  {#if tools}<div class="tools">{@render tools()}</div>{/if}
  <div class="save">
    <div class="status" role="status" class:failed>
      {#if pending}Загрузка файлов…
      {:else if saving}Сохранение…
      {:else if dirty}<span class="dot"></span>{summary}
      {:else if incomplete}Проверка не завершена
      {:else}<Icon data={CheckmarkCircle02Icon} size={19} />Сохранено{/if}
      {@render failure?.()}
    </div>
    {#if dirty || saving}
      {#if review}<button class="review" disabled={pending || saving} onclick={review} aria-label="Посмотреть изменения"
          >Изменения</button
        >{/if}
      <SaveButton {saving} disabled={pending} label={failed ? "Повторить" : "Сохранить"} onclick={save} />
    {/if}
  </div>
</footer>

<style>
  footer,
  .save,
  .tools,
  .status {
    display: flex;
    align-items: center;
  }
  footer {
    flex: none;
    justify-content: flex-end;
    gap: 0.75rem;
    min-height: 4.5rem;
    margin-inline: calc(-1 * var(--page-padding));
    padding: 0.75rem var(--page-padding);
    padding-bottom: max(0.75rem, env(safe-area-inset-bottom));
    border-top: 1px solid var(--border);
    background: var(--surface);
    box-shadow: 0 -6px 22px #10234b08;
    font-size: 0.875rem;
  }
  .tools {
    margin-right: auto;
    gap: 0.25rem;
  }
  .save {
    width: 50%;
    justify-content: flex-end;
    gap: 0.625rem;
    min-width: 0;
  }
  .status {
    min-width: 0;
    gap: 0.4rem;
    color: var(--muted);
    flex-wrap: wrap;
    justify-content: flex-end;
    text-align: right;
    overflow-wrap: anywhere;
    margin-right: 0.25rem;
    font-weight: 500;
  }
  .status :global(svg) {
    color: var(--success);
  }
  .failed {
    color: var(--danger);
  }
  .status :global(.field-error) {
    width: 100%;
    max-height: 15dvh;
    overflow: auto;
  }
  .dot {
    width: 0.45rem;
    height: 0.45rem;
    border-radius: 50%;
    background: var(--primary);
  }
  .save :global(button) {
    font-size: 0.875rem;
    min-height: 2.5rem;
    padding-inline: 0.875rem;
    flex: none;
  }
  .review {
    background: var(--primary-tint);
    color: var(--primary);
    border-color: transparent;
  }
  @container builder (width < 57rem) {
    footer {
      flex-wrap: wrap;
      gap: 0.375rem;
      padding-block: 0.5rem max(0.5rem, env(safe-area-inset-bottom));
      min-height: 3.5rem;
    }
    .save {
      width: 100%;
    }
    .tools {
      width: 100%;
      justify-content: center;
    }
    .tools + .save {
      border-top: 1px solid var(--border);
      padding-top: 0.375rem;
    }
  }
  @container builder (width < 29rem) {
    .save {
      gap: 0.35rem;
    }
    .status {
      font-size: 0.75rem;
    }
    .save:has(.failed) {
      flex-wrap: wrap;
      justify-content: center;
    }
    .status.failed {
      flex-basis: 100%;
      justify-content: center;
      text-align: center;
      gap: 0.125rem;
      margin-right: 0;
    }
    .save :global(button) {
      padding-inline: 0.5rem;
      font-size: 0.8125rem;
    }
    .dot {
      display: none;
    }
  }
</style>
