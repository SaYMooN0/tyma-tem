<script lang="ts">
  import type { DeliveredQuestion } from "$lib/ts/backend/test-taking";
  import type { Choice } from "$lib/ts/backend/questions";
  import { questionKinds } from "../draft/questions";
  import ContentReader from "../content/ContentReader.svelte";
  import ChoiceView from "../ChoiceView.svelte";

  let { question, token, revealed }: { question: DeliveredQuestion; token: string; revealed: boolean } = $props();
  const view = $derived(question.answerPresentation);
  const pairs = $derived(view.kind === "Matching" || view.kind === "Classification");
  const options = $derived(view.kind === "Classification" ? view.categories : view.choices);
  const solution = $derived(revealed ? question.expectedAnswer : null);
  const relations = $derived(
    solution && typeof solution === "object" && !Array.isArray(solution) ? solution : undefined
  );
  const answers = $derived(Array.isArray(solution) ? solution : typeof solution === "string" ? [solution] : []);
  let review = $state<HTMLElement>();

  $effect(() => {
    review?.scrollIntoView({ block: "nearest" });
  });
</script>

{#snippet optionById(id: string)}
  {@const option = options.find((o) => o.id === id)}
  {#if option}<ChoiceView {option} {token} />{:else}—{/if}
{/snippet}

{#snippet choices(list: Choice[], columns: boolean, letters = false)}
  <ol class:columns class:letters>
    {#each list as option (option.id)}
      <li><ChoiceView {option} {token} /></li>
    {/each}
  </ol>
{/snippet}

<div class="slide">
  <p class="kind">{questionKinds[view.kind]}</p>
  <div class="prompt"><ContentReader value={question} {token} /></div>
  {#if options.length && !(solution != null && (pairs || view.kind === "Ordering"))}
    <div class="answers" class:columns={pairs}>
      {#if pairs}{@render choices(view.items, false)}{/if}
      {@render choices(options, !pairs && view.kind !== "Ordering" && options.length > 1, pairs)}
    </div>
  {/if}
  {#if revealed}
    <section aria-label="Разбор вопроса" bind:this={review}>
      {#if solution != null}
        <h3>Правильный ответ</h3>
        {#if view.kind === "FreeInput"}
          <p>{solution}</p>
        {:else if relations}
          {#each view.items as item (item.id)}
            <div class="pair">
              <ChoiceView option={item} {token} /><span>→</span>{@render optionById(relations[item.id])}
            </div>
          {/each}
        {:else}
          <div class="correct">
            {#each answers as id, i}
              {#if i && view.kind === "Ordering"}<span>→</span>{/if}
              <div>{@render optionById(id)}</div>
            {/each}
          </div>
        {/if}
      {:else}
        <h3>Разбор вопроса</h3>
      {/if}
      {#if question.explanation}<p>{question.explanation}</p>
      {:else if solution == null}<p>Ответ разбирает преподаватель.</p>{/if}
    </section>
  {/if}
</div>

<style>
  .slide {
    --preview-content-width: 100%;
    padding: clamp(1.5rem, 4vh, 3rem) 0.5rem;
    overflow-wrap: anywhere;
  }
  .kind {
    color: var(--muted);
    font-size: clamp(1rem, 1.3vw, 1.625rem);
    font-weight: 500;
    margin-bottom: 0.75rem;
  }
  .prompt {
    font-size: clamp(1.75rem, 2.55vw, 3.5rem);
    font-weight: 600;
    line-height: 1.28;
    letter-spacing: -0.02em;
  }
  .slide :global(.cm-editor) {
    font-size: clamp(1.125rem, 1.5vw, 2rem);
    font-weight: 450;
    letter-spacing: normal;
  }
  .slide :global(.cm-editor .cm-scroller) {
    max-height: none;
  }
  .slide :global(.cm-editor .cm-content) {
    flex-shrink: 1;
    min-width: 0;
    white-space: break-spaces;
    overflow-wrap: anywhere;
  }
  .answers,
  section {
    margin-top: clamp(1rem, 3vh, 2.25rem);
    font-size: clamp(1.375rem, 1.9vw, 2.5rem);
  }
  .columns {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 0 2.5rem;
  }
  ol {
    margin: 0;
    padding: 0;
    min-width: 0;
    counter-reset: option;
    list-style: none;
  }
  li {
    display: flex;
    gap: 0.75em;
    align-items: baseline;
    padding: 0.625em 0;
    border-bottom: 1px solid var(--border);
    min-width: 0;
    counter-increment: option;
  }
  .columns > ol li {
    padding-block: 0.45em;
  }
  li::before {
    content: counter(option, decimal-leading-zero);
    color: var(--primary);
    font-weight: 650;
    font-variant-numeric: tabular-nums;
    font-size: 0.875em;
  }
  .letters li::before {
    content: counter(option, upper-alpha);
  }
  section {
    padding: 1.25rem 1.5rem;
    background: color-mix(in srgb, var(--success) 7%, var(--surface));
    border-left: 0.25rem solid var(--success);
    scroll-margin-block: 1.5rem;
  }
  h3 {
    font-size: 0.875em;
    color: var(--success);
    margin-bottom: 0.5rem;
  }
  section p {
    margin-top: 0.5rem;
    white-space: pre-wrap;
  }
  .correct,
  .pair {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 0.5rem 1rem;
    font-weight: 600;
  }
  .correct > div {
    max-width: 100%;
  }
  .pair {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
    padding-block: 0.25rem;
  }
  @media (prefers-reduced-motion: no-preference) {
    .slide,
    section {
      animation: appear var(--motion-move);
    }
    @keyframes appear {
      from {
        opacity: 0;
        transform: translateY(0.375rem);
      }
    }
  }
  @media (max-width: 60rem) {
    ol.columns {
      grid-template-columns: 1fr;
    }
  }

  @media (max-width: 64rem) {
    .slide {
      padding: 1rem 0.25rem;
    }
    .prompt {
      font-size: 1.25rem;
      line-height: 1.35;
    }
    .kind {
      font-size: 0.875rem;
      margin-bottom: 0.5rem;
    }
    .answers,
    section {
      font-size: 1rem;
      margin-top: 0.75rem;
    }
    .columns {
      column-gap: 1rem;
    }
    li {
      gap: 0.5em;
    }
    section {
      padding: 0.75rem;
    }
    .pair {
      column-gap: 0.5rem;
    }
    .slide :global(.cm-editor) {
      font-size: 0.9375rem;
    }
  }
</style>
