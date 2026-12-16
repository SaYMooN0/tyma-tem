<script lang="ts">
  import { goto } from "$app/navigation";
  import TestRow from "./TestRow.svelte";
  import ListMenu from "../ListMenu.svelte";
  import Icon from "../Icon.svelte";
  import {
    Calendar03Icon,
    CheckmarkCircle02Icon,
    ArchiveIcon,
    Delete02Icon,
    ReloadIcon,
    Copy01Icon,
    ViewIcon,
    Task01Icon,
    Add01Icon
  } from "$lib/icons/ui";
  import type { TestCard } from "$lib/ts/backend/tests-storage";
  import { attempts, live, sessions, type Counts } from "$lib/ts/test-activity";
  import { objectLink } from "$lib/ts/navigation";
  import { fullDate } from "$lib/ts/list-view";

  let {
    item,
    token,
    own,
    catalog,
    counts,
    onaction
  }: {
    item: TestCard;
    token: string;
    own: boolean;
    catalog: boolean;
    counts?: Counts;
    onaction: (key: string, trigger: HTMLButtonElement) => void;
  } = $props();
  const id = $derived(item.testId);
  const assign = $derived(objectLink("/sessions/new?testId=" + id));
  const details = $derived(objectLink("/tests/" + id));
  const results = $derived(objectLink("/sessions?view=results&testId=" + id));
  const archived = $derived(item.archivedAt ? new Date(item.archivedAt) : null);
  const count = $derived(item.archived ? counts?.finished : counts?.planned);
  const options = $derived([
    ...(item.archived
      ? [{ key: "restore", label: "Восстановить", icon: ReloadIcon }]
      : [
          { key: "assign", label: "Назначить сессию", icon: Add01Icon, href: assign },
          { key: "details", label: "Посмотреть тест", icon: ViewIcon, href: details }
        ]),
    { key: "copy", label: "Копировать в черновики", icon: Copy01Icon },
    { key: "results", label: "Посмотреть результаты", icon: Task01Icon, href: results },
    ...(own
      ? [
          item.archived
            ? { key: "delete", label: "Удалить", icon: Delete02Icon, danger: true }
            : { key: "archive", label: "Архивировать", icon: ArchiveIcon, danger: true }
        ]
      : [])
  ]);
</script>

{#snippet stat(icon: string, text: string, href: string | null)}
  {#if href}<a {href}><Icon data={icon} size={16} />{text}</a>
  {:else}<span><Icon data={icon} size={16} />{text}</span>{/if}
{/snippet}
<TestRow
  {item}
  {token}
  href={item.archived ? details : assign}
  action={item.archived ? "Посмотреть тест" : "Назначить сессию"}
>
  {#snippet badge()}
    {#if counts?.live}<a class="live" href={objectLink("/sessions?view=live&testId=" + id)}>{live(counts.live)}</a>{/if}
  {/snippet}
  <div class="stats">
    {#if catalog}<span class="owner">{own ? "Моя публикация" : "Другой преподаватель"}</span>{/if}
    {#if counts}
      {@render stat(
        Calendar03Icon,
        sessions(count ?? 0, item.archived),
        count ? objectLink("/sessions?view=" + (item.archived ? "finished" : "planned") + "&testId=" + id) : null
      )}
      {@render stat(CheckmarkCircle02Icon, attempts(counts.attempts), counts.attempts ? results : null)}
    {:else}<span>Статистика недоступна</span>{/if}
  </div>
  {#if archived}<a class="stamp" href={details} title={fullDate(archived)}
      ><time datetime={item.archivedAt}
        >В архиве с {archived.toLocaleDateString("ru", { day: "numeric", month: "long", year: "numeric" })}</time
      ></a
    >{/if}
</TestRow>
<ListMenu
  label={"Действия с тестом «" + item.name + "»"}
  {options}
  onpick={(option, button) => {
    option.href ? void goto(option.href) : onaction(option.key, button);
  }}
/>

<style>
  .stats,
  a,
  span {
    display: flex;
    align-items: center;
  }
  .stats,
  time {
    color: var(--muted);
    font-size: 0.875rem;
    line-height: 1.35;
  }
  .stats {
    gap: 0.45rem 1.25rem;
    flex-wrap: wrap;
  }
  a,
  span {
    gap: 0.375rem;
  }
  a,
  time {
    pointer-events: auto;
    justify-self: start;
  }
  a {
    color: var(--primary);
    text-decoration: none;
    font-weight: 500;
  }
  a:hover {
    text-decoration: underline;
    text-underline-offset: 0.2em;
  }
  a.stamp {
    color: var(--muted);
    font-weight: 400;
  }
  .live {
    flex: none;
    color: #227456;
    font-size: 0.8125rem;
    gap: 0.45rem;
  }
  .live::before {
    content: "";
    width: 0.45rem;
    height: 0.45rem;
    border-radius: 50%;
    background: #35946d;
  }
  .owner {
    font-weight: 550;
  }
</style>
