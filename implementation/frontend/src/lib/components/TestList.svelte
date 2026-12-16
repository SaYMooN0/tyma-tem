<script lang="ts">
  import { page } from "$app/state";
  import { goto, invalidateAll } from "$app/navigation";
  import { tick } from "svelte";
  import { slide } from "svelte/transition";
  import { MediaQuery } from "svelte/reactivity";
  import { toast } from "svelte-sonner";
  import { copyTest, type TestListData } from "$lib/ts/test-list";
  import { byTest, emptyCounts, matchingTests, testSort, type Counts } from "$lib/ts/test-activity";
  import { ApiTestsStorageService as storage, type TestCard } from "$lib/ts/backend/tests-storage";
  import { failureText } from "$lib/ts/backend-result";
  import { objectLink } from "$lib/ts/navigation";
  import ListFrame from "./test-list/ListFrame.svelte";
  import PublishedRow from "./test-list/PublishedRow.svelte";
  import Dialog from "./Dialog.svelte";

  let { data }: { data: TestListData } = $props();
  const archive = $derived(data.section === "archive");
  const token = $derived(data.account.token);
  const userId = $derived(data.account.user.userId);
  const view = $derived((page.shallow?.url ?? page.url).searchParams);
  const options = $derived(testSort(archive));
  const sort = $derived(options.find((o) => o.key === view.get("sort")) ?? options[0]);
  let items = $state.raw<TestCard[]>([]);
  let counts = $state.raw(new Map<string, Counts>());
  let error = $state(""),
    activityError = $state(false),
    loading = $state(true);
  const results = $derived(matchingTests(items, view.get("q") ?? "", sort.key, counts));
  const motion = new MediaQuery("(prefers-reduced-motion: no-preference)");
  let busy = $state(false),
    message = $state(""),
    blocked = $state(false);
  let target = $state.raw<TestCard | null>(null);
  let trigger: HTMLButtonElement | undefined;
  let frame: { focusSearch: () => void };
  let dialog: Dialog;
  let rows: HTMLUListElement;
  let removed: string | undefined;

  $effect(() => {
    const { controller, result, section, account } = data;
    loading = true;
    error = "";
    activityError = false;
    items = [];
    void result
      .then(([tests, activity]) => {
        if (controller.signal.aborted) return;
        if (!tests.isOk) {
          if (tests.errKey === "Unauthenticated") {
            sessionStorage.removeItem("tthack.identity");
            void goto("/login", { replace: true });
          } else error = failureText(tests);
          return;
        }
        items = tests.items.filter(
          (t) => t.archived === (section === "archive") && (section === "catalog" || t.authorId === account.user.userId)
        );
        activityError = !activity.isOk;
        counts = byTest(activity.isOk ? activity.items : []);
      })
      .catch(() => {
        if (!controller.signal.aborted) error = "Не удалось получить список тестов.";
      })
      .finally(() => {
        if (!controller.signal.aborted) loading = false;
      });
    return () => controller.abort();
  });
  function collapse(node: HTMLElement, id: string) {
    return slide(node, { duration: removed === id && motion.current ? 180 : 0 });
  }
  async function action(key: string, item: TestCard, button: HTMLButtonElement) {
    if (busy) return;
    trigger = button;
    if (key === "copy") {
      busy = true;
      try {
        const version = await storage.read(fetch, token, item.testId);
        if (!version.isOk) return toast.error(failureText(version));
        const result = await copyTest(token, version.content);
        if (!result.isOk) return toast.error(failureText(result));
        toast.success("Тест скопирован в черновики");
        await goto("/drafts/" + result.draftTestId);
      } finally {
        busy = false;
      }
      return;
    }
    if (key === "restore") return change(item, true);
    target = item;
    message = "";
    blocked = false;
    await tick();
    dialog.open();
  }
  async function change(item: TestCard, restore = false) {
    if (busy) return;
    busy = true;
    message = "";
    const id = item.testId;
    const index = results.indexOf(item);
    const next = results[index + 1] ?? results[index - 1];
    try {
      const response =
        item.archived && !restore
          ? await storage.delete(fetch, token, id)
          : await storage.archive(fetch, token, id, !restore);
      if (!response.isOk) {
        if (restore) toast.error(failureText(response));
        else {
          message = failureText(response);
          blocked = response.errKey === "TestHasSessions";
        }
        return;
      }
      trigger = undefined;
      if (!restore) dialog.close();
      removed = id;
      items = items.filter((t) => t.testId !== id);
      if (restore)
        toast.success("Тест восстановлен", {
          action: { label: "Перейти к тесту", onClick: () => void goto("/tests/" + id) }
        });
      else toast.success(item.archived ? "Тест удалён" : "Тест перенесён в архив");
      await tick();
      const focus = next && rows?.querySelector<HTMLAnchorElement>('[data-test="' + next.testId + '"] a');
      if (focus) focus.focus({ preventScroll: true });
      else frame.focusSearch();
    } finally {
      busy = false;
    }
  }
</script>

<ListFrame
  bind:this={frame}
  title={data.title}
  {userId}
  total={items.length}
  count={results.length}
  {loading}
  error={error || (activityError && items.length ? "Не удалось загрузить статистику сессий." : "")}
  reload={() => void invalidateAll()}
  {sort}
  {options}
  emptyTitle={archive
    ? "Архив пуст"
    : data.section === "catalog"
      ? "В каталоге пока нет тестов"
      : "Пока нет опубликованных тестов"}
  emptyText={archive
    ? "Здесь появятся тесты, которые вы перенесёте в архив."
    : data.section === "catalog"
      ? "Здесь появятся опубликованные тесты преподавателей."
      : "Опубликуйте тест из черновиков, чтобы назначить сессию."}
>
  <ul bind:this={rows} aria-label={data.title} aria-busy={busy}>
    {#each results as item (item.testId)}
      <li data-test={item.testId} out:collapse={item.testId}>
        <PublishedRow
          {item}
          {token}
          own={item.authorId === userId}
          catalog={data.section === "catalog"}
          counts={activityError ? undefined : (counts.get(item.testId) ?? emptyCounts)}
          onaction={(key, button) => action(key, item, button)}
        />
      </li>
    {/each}
  </ul>
</ListFrame>
<Dialog
  bind:this={dialog}
  label={archive ? "Удалить тест?" : "Архивировать тест?"}
  width="29rem"
  blocked={busy}
  onclose={() => {
    target = null;
    trigger?.focus({ preventScroll: true });
    trigger = undefined;
  }}
>
  <div class="confirm">
    <h2>{archive ? "Удалить тест?" : "Архивировать тест?"}</h2>
    {#if !blocked}
      <p>
        «{target?.name}» {archive
          ? "будет удалён без возможности восстановления. Ведомости и результаты сохранятся."
          : "исчезнет из каталога. Вы сможете восстановить тест в любое время."}
      </p>
    {/if}
    {#if message}<p role="alert" class="error">{message}</p>{/if}
    {#if blocked}<p class="quiet">
        Если сессию назначил другой преподаватель, попросите его отменить или завершить её.
      </p>{/if}
    <div class="buttons">
      <button disabled={busy} onclick={() => dialog.close()}>{blocked ? "Закрыть" : "Отмена"}</button>
      {#if blocked}
        <a class="button" href={objectLink("/sessions?testId=" + target?.testId)}>Мои сессии</a>
      {:else}
        <button class="danger" disabled={busy} onclick={() => target && change(target)}
          >{archive ? "Удалить" : "Архивировать"}</button
        >
      {/if}
    </div>
  </div>
</Dialog>

<style>
  .confirm {
    display: grid;
    gap: 0.875rem;
    overflow-wrap: anywhere;
  }
  .buttons {
    display: flex;
    justify-content: flex-end;
    align-items: center;
    gap: 0.75rem;
    margin-top: 0.5rem;
  }
  button.danger {
    background: var(--danger);
    border-color: var(--danger);
    color: var(--surface);
  }
  button.danger:hover {
    background: color-mix(in srgb, var(--danger) 88%, var(--text));
  }
</style>
