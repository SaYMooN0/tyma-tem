<script lang="ts">
  import { untrack } from "svelte";
  import { recovery } from "$lib/ts/recovery";
  import { beforeNavigate, goto } from "$app/navigation";
  import { page } from "$app/state";
  import { logout } from "$lib/ts/navigation";
  import { ArrowRight02Icon, CheckmarkCircle02Icon } from "$lib/icons/ui";
  import Dialog from "../Dialog.svelte";
  import Icon from "../Icon.svelte";
  import CoverView from "./CoverView.svelte";
  import SavePanel from "./SavePanel.svelte";
  import SaveButton from "./SaveButton.svelte";
  import { isFile, changeCount, labels, displayDuration, displayVisibility, type MainForm } from "./main-form";
  import { navigationOptions } from "./modes";
  import type { MainEditor } from "./main-editor.svelte";

  let {
    changes,
    draftId,
    token,
    save,
    focusError
  }: {
    draftId: string;
    focusError: () => void;
    changes: MainEditor["changes"];
    token: string;
    save: () => Promise<boolean>;
  } = $props();
  let reviewing = $state(false);
  let review: Dialog;

  const backup = untrack(() =>
    recovery<{ value: MainForm; keys: (keyof MainForm)[]; fileName?: string; unconfirmed: boolean }>(
      page.data.account?.user.userId,
      "main." + draftId
    )
  );
  let missingCover = $state("");
  let recovered = $state(false);
  let storageError = $state(false);
  untrack(() => {
    const local = backup.read();
    const form = local?.value;
    if (
      !form?.cover ||
      !form.duration ||
      !form.resultVisibility ||
      !form.correctAnswersVisibility ||
      typeof form.name !== "string"
    )
      return;
    if (!Array.isArray(local?.keys)) return;
    // Keep newer server values for every field the author did not edit here.
    for (const key of local.keys) {
      if (!Object.hasOwn(labels, key) || (key === "cover" && local.fileName)) continue;
      Object.assign(changes.value, { [key]: form[key] });
    }
    changes.unconfirmed = local.unconfirmed;
    missingCover = local.fileName ?? "";
    recovered = changes.dirty;
  });
  $effect(() => {
    const value = changes.value;
    const file = isFile(value.cover) ? value.cover : undefined;
    if (file) missingCover = "";
    if (!changes.dirty) recovered = false;
    storageError = !backup.write(
      changes.dirty
        ? {
            value: file ? { ...value, cover: changes.saved.cover } : value,
            keys: changes.keys,
            fileName: file?.name,
            unconfirmed: changes.unconfirmed
          }
        : undefined
    );
  });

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
      next?.();
    }
  }
</script>

<svelte:window onkeydown={shortcut} />

{#snippet failure()}
  {#if storageError && changes.dirty}
    <span class="field-error" role="alert">Черновик недоступен. Сохраните настройки до выхода.</span>
  {:else if isFile(changes.value.cover)}
    <small>Загрузите обложку кнопкой «Сохранить» до выхода.</small>
  {:else if missingCover}
    <small>Выберите обложку повторно · {missingCover}</small>
  {:else if recovered}
    <small>Восстановлены изменения с этого устройства</small>
  {/if}
  {#if changes.error && changes.dirty}
    <p class="field-error" role="alert">{changes.error}</p>
  {/if}
{/snippet}

<SavePanel
  dirty={changes.dirty}
  saving={changes.saving}
  failed={!!changes.error || changes.unconfirmed}
  {summary}
  {failure}
  review={changes.keys.length ? openReview : undefined}
  save={() => submit()}
/>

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
  .mode,
  .empty {
    display: flex;
    align-items: center;
    gap: 0.625rem;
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
