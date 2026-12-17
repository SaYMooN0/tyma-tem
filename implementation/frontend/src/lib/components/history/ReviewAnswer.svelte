<script lang="ts">
  import type { Answer, Choice, Presentation } from "$lib/ts/backend/questions";
  import ChoiceView from "../ChoiceView.svelte";
  import Icon from "../Icon.svelte";
  import { ArrowRight02Icon } from "$lib/icons/ui";

  let {
    answer,
    presentation,
    token,
    attemptId
  }: {
    answer: Answer | null | undefined;
    presentation: Presentation;
    token: string;
    attemptId?: string;
  } = $props();

  const choices = $derived(new Map(presentation.choices.map((choice) => [choice.id, choice])));
</script>

{#snippet option(choice?: Choice)}
  {#if choice}
    <ChoiceView option={choice} {token} {attemptId} />
  {:else}
    <span class="quiet">Нет варианта</span>
  {/if}
{/snippet}

{#if answer == null}
  <p class="quiet">Ответ не дан</p>
{:else if typeof answer === "string"}
  {#if presentation.kind === "FreeInput"}
    <p class="question-text">{answer}</p>
  {:else}
    {@render option(choices.get(answer))}
  {/if}
{:else if Array.isArray(answer)}
  <svelte:element this={presentation.kind === "Ordering" ? "ol" : "ul"}>
    {#each answer as id}<li>{@render option(choices.get(id))}</li>{/each}
  </svelte:element>
{:else if presentation.kind === "Classification"}
  {@const groups = answer}
  {#each presentation.categories as category}
    {@const items = presentation.items.filter((item) => groups[item.id] === category.id)}
    <div>
      <div class="category">{@render option(category)}</div>
      {#if items.length}
        <ul>
          {#each items as item}<li>{@render option(item)}</li>{/each}
        </ul>
      {:else}
        <p class="quiet">Нет элементов</p>
      {/if}
    </div>
  {/each}
  {#each presentation.items.filter((item) => !groups[item.id]) as item}
    <div>{@render option(item)} <span class="quiet">без категории</span></div>
  {/each}
{:else}
  {@const pairs = answer}
  {#each presentation.items as item}
    <div class="pair">
      <div>{@render option(item)}</div>
      <Icon data={ArrowRight02Icon} size={16} />
      <div>{@render option(choices.get(pairs[item.id]))}</div>
    </div>
  {/each}
{/if}

<style>
  .category {
    font-weight: 600;
  }
  ul,
  ol {
    display: grid;
    gap: 0.375rem;
    margin: 0;
    padding-inline-start: 1.5rem;
  }
  .category + ul {
    margin-top: 0.375rem;
  }
  li {
    min-width: 0;
    padding-left: 0.125rem;
  }
  li::marker {
    color: var(--muted);
    font-weight: 550;
  }
  .pair {
    display: grid;
    grid-template-columns: minmax(0, 2fr) auto minmax(0, 3fr);
    gap: 0.5rem;
    align-items: center;
  }
  .pair + .pair {
    border-top: 1px solid var(--border);
    padding-top: 0.75rem;
  }
</style>
