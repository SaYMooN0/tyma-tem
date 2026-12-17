<script lang="ts">
  import { beforeNavigate, goto } from "$app/navigation";
  import { page } from "$app/state";
  import { logout } from "$lib/ts/navigation";
  import { ArrowRight02Icon, CheckmarkCircle02Icon } from "$lib/icons/ui";
  import Dialog from "../Dialog.svelte";
  import Icon from "../Icon.svelte";
  import CoverView from "./CoverView.svelte";
  import SaveButton from "./SaveButton.svelte";
  import { changeCount, labels, displayDuration, displayVisibility, type MainForm } from "./main-form";
  import { navigationOptions } from "./modes";
  import type { MainEditor } from "./main-editor.svelte";

  let {
    changes,
    token,
    save,
    focusError
  }: { focusError: () => void; changes: MainEditor["changes"]; token: string; save: () => Promise<boolean> } = $props();
  let success = $state(false);
  let reviewing = $state(false);
  let review: Dialog;

  function openReview() {
    reviewing = true;
    review.open();
  }

  function undo(key?: keyof MainForm) {
    changes.reset(key);
    if (!changes.keys.length) review.focusClose();
  }

  function closeReview() {
    reviewing = false;
    if (!changes.keys.length && !document.querySelector("dialog[open]"))
      document.querySelector<HTMLElement>(".builder nav [aria-current]")?.focus();
  }

  let leave: Dialog;
  let proceed: (() => void) | undefined;
  // Once a field changes, any previous server response refers to an older edit.
  $effect(() => {
    changes.keys;
    changes.error = "";
  });
  const summary = $derived(changes.keys.length ? changeCount(changes.keys.length) : "Сохранение не подтверждено");

  $effect(() => {
    if (!success) return;
    if (changes.dirty) {
      success = false;
      return;
    }
    const timer = setTimeout(() => (success = false), 2400);
    return () => clearTimeout(timer);
  });

  $effect(() => {
    if (!changes.dirty && !changes.saving) return;
    function protect(event: BeforeUnloadEvent) {
      event.preventDefault();
      event.returnValue = true;
    }
    window.addEventListener("beforeunload", protect);
    return () => window.removeEventListener("beforeunload", protect);
  });
  beforeNavigate((nav) => {
    if ((!changes.dirty && !changes.saving) || nav.willUnload || !nav.to) return;
    const url = nav.to.url;
    if (url.href === page.url.href) return;
    nav.cancel();
    if (changes.saving) return;
    const samePage = url.pathname === page.url.pathname;
    if (nav.type === "popstate") proceed = () => history.go(nav.delta);
    else if (url.pathname === "/login") proceed = () => void logout();
    else proceed = () => void goto(url, { replace: samePage, reset: !samePage });
    review.close();
    leave.open();
  });

  function shortcut(event: KeyboardEvent) {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey || event.code !== "KeyS") return;
    event.preventDefault();
    if (event.repeat || event.isComposing || changes.saving || !changes.dirty) return;
    if (document.querySelector("dialog[open]") && !review.isOpen() && !leave.isOpen()) return;
    void submit(leave.isOpen());
  }

  async function submit(navigate = false) {
    if (changes.saving || !changes.dirty) return;
    if (!(await save())) {
      if (!changes.error) {
        review.close();
        leave.close();
        focusError();
      }
      return;
    }
    const next = navigate ? proceed : undefined;
    review.close();
    leave.close();
    if (!changes.dirty) {
      success = true;
      next?.();
    }
  }
</script>

<svelte:window onkeydown={shortcut} />

{#snippet failure()}
  {#if changes.error && changes.dirty}
    <p class="field-error" role="alert">{changes.error}</p>
  {/if}
{/snippet}

{#if changes.dirty || changes.saving || success}
  <div class="panel">
    <div class="status" role="status">
      {#if changes.saving}
        Сохраняем изменения…
      {:else if changes.dirty}
        {summary}
      {:else}
        <span class="saved"><Icon data={CheckmarkCircle02Icon} size={20} />Изменения сохранены</span>
      {/if}
      {@render failure()}
    </div>
    {#if changes.dirty || changes.saving}
      <div class="actions">
        {#if changes.keys.length || changes.saving}
          <button disabled={changes.saving} onclick={openReview}>Посмотреть изменения</button>
        {/if}
        <SaveButton
          saving={changes.saving}
          label={changes.error || changes.unconfirmed ? "Повторить" : "Сохранить"}
          onclick={() => submit()}
        />
      </div>
    {/if}
  </div>
{/if}

{#snippet value(form: MainForm, key: keyof MainForm)}
  {#if key === "cover"}
    <div class="thumbnail"><CoverView value={form.cover} {token} /></div>
  {:else if key === "navigation"}
    {@const option = navigationOptions.find((item) => item.value === form.navigation)}
    {#if option}<span class="mode"><Icon data={option.icon} size={20} strokeWidth={1.5} />{option.label}</span>{/if}
  {:else if key === "name"}
    {form.name.trim() || "Без названия"}
  {:else if key === "allowAnswerEditing"}
    {form[key] ? "Разрешено" : "Запрещено"}
  {:else if key === "blockSuspiciousActions"}
    {form[key] ? "Включено" : "Выключено"}
  {:else if key === "duration"}
    {displayDuration(form)}
  {:else}
    {displayVisibility(form[key])}
  {/if}
{/snippet}

<Dialog
  bind:this={review}
  onclose={closeReview}
  framed
  width="46rem"
  label="Изменения в тесте"
  blocked={changes.saving}
>
  {#if reviewing}
    {#if changes.keys.length}
      <div class="columns">
        <span>{changes.unconfirmed ? "Последнее подтверждение" : "Сохранено"}</span><span>Сейчас</span>
      </div>
      {#each changes.keys as key (key)}
        <div class="change">
          <h3>{labels[key]}</h3>
          <div class="before">{@render value(changes.saved, key)}</div>
          <span class="arrow"><Icon data={ArrowRight02Icon} size={18} /></span>
          <div>{@render value(changes.value, key)}</div>
          <button
            class="undo"
            aria-label={"Откатить изменение «" + labels[key] + "»"}
            disabled={changes.saving}
            onclick={() => undo(key)}>Откатить</button
          >
        </div>
      {/each}
      {#if changes.keys.length > 1}
        <button class="reset" disabled={changes.saving} onclick={() => undo()}>Откатить всё</button>
      {/if}
      {@render failure()}
    {:else if changes.unconfirmed}
      <p role="status">Сохранение не подтверждено. Повторите сохранение текущих значений.</p>
    {:else}
      <div class="empty" role="status">
        <Icon data={CheckmarkCircle02Icon} size={28} strokeWidth={1.5} />Нет несохранённых изменений
      </div>
    {/if}
  {/if}
</Dialog>

<Dialog bind:this={leave} label="Сохранить изменения?" blocked={changes.saving} onclose={() => (proceed = undefined)}>
  {#if changes.unconfirmed}
    <p>Не удалось подтвердить сохранение. Сохраните текущие значения, чтобы продолжить.</p>
  {:else}
    <p>На вкладке «Главное» есть несохранённые изменения. Сохраните их, чтобы продолжить.</p>
  {/if}
  {@render failure()}
  {#snippet actions()}
    <button disabled={changes.saving} onclick={() => leave.close()}>Остаться</button>
    <SaveButton saving={changes.saving} label="Сохранить и перейти" onclick={() => submit(true)} />
  {/snippet}
</Dialog>

<style>
  .panel {
    flex: none;
    display: flex;
    align-items: center;
    justify-content: space-between;
    flex-wrap: wrap;
    gap: 1rem;
    margin-inline: calc(-1 * var(--page-padding));
    padding: 0.875rem var(--page-padding);
    min-height: 4.375rem;
    border-top: 1px solid var(--border);
    background: var(--surface);
    font-size: 0.875rem;
    font-weight: 550;
  }
  .status {
    flex: 1 0 min(100%, 14rem);
    min-width: 0;
    overflow-wrap: anywhere;
  }
  .actions,
  .mode,
  .empty,
  .saved {
    display: flex;
    align-items: center;
    gap: 0.625rem;
  }
  .actions {
    max-width: 100%;
    margin-left: auto;
  }
  .saved {
    color: var(--success);
  }
  .panel .field-error {
    max-height: 18dvh;
    overflow: auto;
    margin-top: 0.125rem;
  }
  @media (max-width: 62rem) {
    .panel {
      gap: 0.625rem;
      padding-block: 0.625rem;
      min-height: 3.875rem;
    }
    .actions :global(button) {
      padding-inline: 0.625rem;
      font-size: 0.875rem;
    }
  }
  @media (width < 40rem) {
    .panel {
      gap: 0.5rem;
      padding-bottom: max(0.625rem, env(safe-area-inset-bottom));
    }
    .status,
    .actions {
      flex-basis: 100%;
    }
    .actions {
      gap: 0.5rem;
    }
    .actions :global(button) {
      flex: auto;
      min-height: 2.75rem;
      padding-inline: 0.5rem;
    }
  }
  .field-error {
    font-size: 0.875rem;
    margin-top: 0.5rem;
    overflow-wrap: anywhere;
  }
  .columns,
  .change {
    display: grid;
    grid-template-columns: minmax(0, 1fr) 1.25rem minmax(0, 1fr) 6rem;
    align-items: center;
    gap: 0.25rem 1rem;
  }
  .columns {
    font-size: 0.875rem;
    font-weight: 550;
    color: var(--muted);
    padding-bottom: 0.75rem;
  }
  .columns span:last-child {
    grid-column: 3;
  }
  .change {
    border-top: 1px solid var(--border);
    padding: 0.875rem 0;
    overflow-wrap: anywhere;
  }
  .change h3 {
    grid-column: 1/-1;
    font-size: 0.875rem;
    font-weight: 600;
    letter-spacing: normal;
  }
  .arrow,
  .before {
    color: var(--muted);
  }
  .arrow {
    display: flex;
  }
  .thumbnail {
    max-width: 9rem;
    margin-top: 0.5rem;
  }
  .undo,
  .reset {
    border: 0;
  }
  .reset {
    margin-top: 0.5rem;
  }
  .empty {
    justify-content: center;
    padding: 2rem;
    color: var(--muted);
  }
</style>
