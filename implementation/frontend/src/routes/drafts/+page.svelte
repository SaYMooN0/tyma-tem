<script lang="ts">
  import type { PageProps } from "./$types";
  import { tick, onMount, onDestroy } from "svelte";
  import { slide } from "svelte/transition";
  import { MediaQuery } from "svelte/reactivity";
  import { invalidate } from "$app/navigation";
  import { page } from "$app/state";
  import { toast } from "svelte-sonner";

  import Dialog from "$lib/components/Dialog.svelte";

  import type { DraftCard } from "$lib/ts/backend/tests-creation";
  import DraftRow from "./_c_drafts/DraftRow.svelte";
  import ListFrame from "$lib/components/test-list/ListFrame.svelte";
  import { DraftList } from "./_ts_drafts/drafts.svelte";
  import { currentSort, matchingDrafts, sortOptions } from "$lib/ts/list-view";

  let { data }: PageProps = $props();
  const list = new DraftList();
  const motion = new MediaQuery("(prefers-reduced-motion: no-preference)");
  const view = $derived(page.shallow?.url ?? page.url);
  const query = $derived(view.searchParams.get("q") ?? "");
  const sort = $derived(currentSort(view.searchParams));
  const results = $derived(matchingDrafts(list.items, query, sort));
  let frame: { focusSearch: () => void };
  let dialog: Dialog;
  let confirmButton: HTMLButtonElement;
  let rows = $state<HTMLUListElement>();
  let target = $state.raw<DraftCard | null>(null);
  let now = $state(new Date());

  let removed: string | undefined;
  let trigger: HTMLButtonElement | undefined;

  $effect(() => {
    void list.receive(data.request);
  });
  onDestroy(() => list.dispose());
  onMount(() => {
    const timer = setInterval(() => (now = new Date()), 15000);
    return () => clearInterval(timer);
  });

  function reload() {
    if (!list.refreshing && !list.deleting) void invalidate("drafts:list");
  }
  async function askDelete(item: DraftCard, button: HTMLButtonElement) {
    trigger = button;
    list.deleteError = "";
    target = item;
    await tick();
    dialog.open();
  }
  async function confirmDelete() {
    if (!target || list.deleting) return;
    const id = target.draftTestId;
    const index = results.findIndex((item) => item.draftTestId === id);
    const next = results[index + 1] ?? results[index - 1];
    removed = id;
    if (!(await list.remove(data.account.token, id))) {
      removed = undefined;
      await tick();
      confirmButton?.focus({ preventScroll: true });
      return;
    }
    trigger = undefined;
    dialog.close();
    toast.success("Черновик удалён");
    await tick();
    const focus = next && rows?.querySelector<HTMLAnchorElement>('[data-draft="' + next.draftTestId + '"] a');
    if (focus) focus.focus({ preventScroll: true });
    else frame.focusSearch();
  }
  function collapse(node: HTMLElement, id: string) {
    return slide(node, { duration: removed === id && motion.current ? 180 : 0 });
  }
</script>

<ListFrame
  bind:this={frame}
  title="Черновики"
  userId={data.account.user.userId}
  total={list.items.length}
  count={results.length}
  loading={list.state.stateName === "loading"}
  refreshing={list.refreshing}
  error={list.state.stateName === "error" ? list.state.message : list.refreshError}
  {reload}
  {sort}
  options={sortOptions}
  emptyTitle="Пока нет черновиков"
  emptyText="Создайте тест в боковом меню. Здесь можно будет продолжить работу над ним."
>
  <ul bind:this={rows} aria-label="Черновики тестов" aria-busy={list.refreshing}>
    {#each results as draft (draft.draftTestId)}
      <li data-draft={draft.draftTestId} out:collapse={draft.draftTestId}>
        <DraftRow {draft} token={data.account.token} {now} onremove={(button) => askDelete(draft, button)} />
      </li>
    {/each}
  </ul>
</ListFrame>
<Dialog
  bind:this={dialog}
  label="Удалить черновик"
  width="28rem"
  blocked={list.deleting}
  onclose={() => {
    target = null;
    trigger?.focus({ preventScroll: true });
    trigger = undefined;
  }}
>
  <div class="confirm">
    <h2>Удалить черновик?</h2>
    <p>«{target?.name || "Без названия"}» будет удалён без возможности восстановления.</p>
    {#if list.deleteError}<p class="error" role="alert">{list.deleteError}</p>{/if}
    <div class="buttons">
      <button disabled={list.deleting} onclick={() => dialog.close()}>Отмена</button>
      <button
        class="delete"
        bind:this={confirmButton}
        disabled={list.deleting}
        aria-busy={list.deleting}
        onclick={confirmDelete}
      >
        <span class:invisible={list.deleting}>Удалить</span>
        {#if list.deleting}<span class="spinner" aria-hidden="true"></span>{/if}
      </button>
    </div>
  </div>
</Dialog>

<style>
  .buttons {
    display: flex;
    align-items: center;
  }
  .confirm {
    display: grid;
    gap: 0.875rem;
  }
  .confirm p {
    overflow-wrap: anywhere;
  }
  .buttons {
    justify-content: flex-end;
    gap: 0.75rem;
    margin-top: 0.5rem;
  }
  button.delete,
  button.delete:disabled {
    position: relative;
    background: var(--danger);
    border-color: var(--danger);
    color: var(--surface);
  }
  button.delete:not(:disabled):hover {
    background: color-mix(in srgb, var(--danger) 88%, var(--text));
  }
  .invisible {
    opacity: 0;
  }
  .spinner {
    width: 1rem;
    height: 1rem;
    border: 0.125rem solid currentColor;
    border-right-color: transparent;
    border-radius: 50%;
  }
  .delete .spinner {
    position: absolute;
  }
  @media (prefers-reduced-motion: no-preference) {
    .spinner {
      animation: spin 0.75s linear infinite;
    }
    @keyframes spin {
      to {
        transform: rotate(360deg);
      }
    }
  }
</style>
