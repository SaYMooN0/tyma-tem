<script lang="ts">
  import type { DraftCard } from "$lib/ts/backend/tests-creation";
  import { objectLink } from "$lib/ts/navigation";
  import { Delete02Icon } from "$lib/icons/ui";
  import TestRow from "$lib/components/test-list/TestRow.svelte";
  import ListMenu from "$lib/components/ListMenu.svelte";
  import { fullDate, modifiedLabel } from "$lib/ts/list-view";
  let {
    draft,
    token,
    now,
    onremove
  }: { draft: DraftCard; token: string; now: Date; onremove: (trigger: HTMLButtonElement) => void } = $props();
  const changed = $derived(new Date(draft.updatedAt));
  const updated = $derived(modifiedLabel(changed, now));
</script>

<TestRow item={draft} {token} href={objectLink("/drafts/" + draft.draftTestId)} action="Открыть черновик">
  <a href={objectLink("/drafts/" + draft.draftTestId)} tabindex="-1"
    ><time datetime={draft.updatedAt} title={fullDate(changed)}
      >Изменён {updated.charAt(0).toLocaleLowerCase("ru") + updated.slice(1)}</time
    ></a
  >
</TestRow>
<ListMenu
  label={"Действия с черновиком «" + (draft.name || "Без названия") + "»"}
  options={[{ key: "delete", label: "Удалить", danger: true, icon: Delete02Icon }]}
  onpick={(_, trigger) => onremove(trigger)}
/>

<style>
  a {
    text-decoration: none;

    color: var(--muted);
    font-size: 0.875rem;
    line-height: 1.35;
    justify-self: start;
    pointer-events: auto;
  }
</style>
