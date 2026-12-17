<script lang="ts">
  import type { DraftCard } from "$lib/ts/backend/tests-creation";
  import type { Snippet } from "svelte";
  import type { TestCard } from "$lib/ts/backend/tests-storage";
  import { modes } from "$lib/ts/schedule";
  import {
    BookOpen01Icon,
    ArchiveIcon,
    Task01Icon,
    Clock01Icon,
    FreeNavigationIcon,
    OnlyForwardIcon,
    TeacherModeIcon
  } from "$lib/icons/ui";
  import Cover from "$lib/components/draft/Cover.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import { questionCount, timeLimit } from "$lib/ts/list-view";

  let {
    item,
    token,
    href,
    action,
    children,
    badge
  }: {
    item: DraftCard | TestCard;
    token: string;
    href: string;
    action: string;
    children: Snippet;
    badge?: Snippet;
  } = $props();
  const archived = $derived("archived" in item && item.archived);
  const modeIcons = {
    FreeNavigation: FreeNavigationIcon,
    OnlyForward: OnlyForwardIcon,
    SharedAndControlled: TeacherModeIcon
  };
  const name = $derived(item.name || "Без названия");
  const mode = $derived(item.navigation);
</script>

{#snippet detail(icon: string, text: string, hint: string)}
  <span class="detail">
    <Icon data={icon} size={16} strokeWidth={1.65} />
    <span>{text}</span>
    <span class="hint" role="tooltip">{hint}</span>
  </span>
{/snippet}

<div class="row">
  <a class="main" {href} aria-label={action + " · " + name} title={name}>
    <div class="cover" class:archived>
      <Cover value={item.cover} {token} />
      {#if archived}<span class="archive"><Icon data={ArchiveIcon} size={17} /></span>{/if}
    </div>
  </a>
  <div class="info">
    <div class="heading">
      <h2 title={name}>{name}</h2>
      {@render badge?.()}
    </div>
    <a class="details" {href} tabindex="-1">
      {@render detail(
        BookOpen01Icon,
        questionCount(item.bankQuestionCount) + " в банке",
        "Все вопросы, добавленные в тест"
      )}
      {@render detail(
        Task01Icon,
        questionCount(item.variantQuestionCount) + " в варианте",
        "Сколько вопросов получит студент"
      )}
      {@render detail(modeIcons[mode], modes[mode], "Режим навигации по вопросам")}
      {@render detail(Clock01Icon, timeLimit(item.attemptDurationSeconds), "Время на попытку")}
    </a>
    {@render children()}
  </div>
</div>

<style>
  .row {
    position: relative;
    display: flex;
    align-items: center;
    gap: 1.25rem;
    padding: 0.75rem 4.5rem 0.75rem 0.75rem;
    border-radius: var(--radius-large);
    color: var(--text);
    text-decoration: none;
  }
  .row:hover {
    background: var(--editor-surface);
  }
  .row:active {
    background: var(--primary-tint);
  }
  .row:has(a:focus-visible) {
    outline: 0.125rem solid var(--primary);
    outline-offset: -0.125rem;
  }
  .heading {
    display: flex;
    gap: 0.875rem;
    align-items: center;
  }
  a {
    color: inherit;
    text-decoration: none;
    outline: none;
  }
  a.main {
    flex: none;
  }
  a.main::after {
    content: "";
    position: absolute;
    inset: 0;
    border-radius: var(--radius-large);
  }
  .cover,
  .info {
    pointer-events: none;
  }

  .archive {
    position: absolute;
    left: 0.5rem;
    top: 0.5rem;
    display: flex;
    padding: 0.3125rem;
    border-radius: var(--radius);
    background: rgb(24 37 60 / 65%);
    color: white;
  }
  .archived {
    position: relative;
    filter: saturate(55%);
  }
  .cover {
    width: var(--cover-width);
    border-radius: var(--radius);
    overflow: hidden;
  }
  .info {
    position: relative;
    flex: 1;
    container-type: inline-size;
    display: grid;
    min-width: 0;
    gap: 0.625rem;
  }
  h2 {
    display: -webkit-box;
    overflow: hidden;
    -webkit-line-clamp: 2;
    line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow-wrap: anywhere;
    font-size: 1.125rem;
    line-height: 1.35;
    font-weight: 620;
    letter-spacing: -0.015em;
  }
  .details {
    pointer-events: auto;
    --time-width: 7rem;
    display: grid;
    grid-template-columns: 180fr 202fr 188fr var(--time-width);
    max-width: calc(36.75rem + var(--time-width));
    gap: 0.375rem;
    min-width: 0;
    font-size: clamp(0.75rem, 1.75cqi, 0.8125rem);
  }
  @container (width < 43rem) {
    .details {
      grid-template-columns: repeat(2, minmax(0, 12.625rem));
      font-size: 0.8125rem;
    }
  }
  @container (width < 25.625rem) {
    .details {
      grid-template-columns: minmax(0, 12.625rem);
    }
  }
  .detail {
    position: relative;
    display: flex;
    align-items: center;
    justify-content: center;
    gap: 0.3125rem;
    min-width: 0;
    padding: 0.3125rem 0.25rem;
    border-radius: var(--radius);
    background: #edf2f8;
    border: 1px solid #d2dce9;
    color: var(--muted);
    line-height: 1.375;
    font-weight: 500;
    font-variant-numeric: tabular-nums;
  }
  .detail:last-child {
    max-width: var(--time-width);
  }
  .detail :global(svg) {
    flex: none;
  }
  .hint {
    position: absolute;
    z-index: 1;
    bottom: calc(100% + 0.5625rem);
    left: 50%;
    transform: translateX(-50%);
    width: max-content;
    max-width: 16rem;
    padding: 0.375rem 0.625rem;
    border-radius: var(--radius);
    background: var(--text);
    color: var(--surface);
    font-size: 0.75rem;
    font-weight: 450;
    text-align: center;
    pointer-events: none;
    visibility: hidden;
  }
  .hint::after {
    content: "";
    position: absolute;
    top: calc(100% - 1px);
    left: 50%;
    transform: translateX(-50%);
    border-inline: 0.375rem solid transparent;
    border-top: 0.375rem solid var(--text);
  }
  .detail:hover .hint {
    visibility: visible;
    transition: visibility 0s var(--tooltip-delay);
  }
  @media (width < 40rem) {
    .row {
      display: block;
      padding: 0.75rem 0;
    }
    .cover {
      position: absolute;
      top: 0.875rem;
      left: 0;
    }
    .archive {
      inset: 0.25rem auto auto 0.25rem;
      padding: 0.1875rem;
    }
    .heading {
      padding-inline: calc(var(--cover-width) + 0.5rem) 3rem;
      min-height: 2.75rem;
      flex-wrap: wrap;
      gap: 0.25rem;
    }
    h2 {
      font-size: 1rem;
      -webkit-line-clamp: 3;
      line-clamp: 3;
    }
    .details {
      grid-template-columns: repeat(2, minmax(0, 1fr));
      font-size: 0.75rem;
    }
    .detail:last-child,
    .hint {
      max-width: 100%;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .row {
      transition: background-color var(--motion-color);
    }
  }
</style>
