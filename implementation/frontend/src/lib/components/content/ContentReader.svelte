<script lang="ts">
  import { untrack, onDestroy } from "svelte";
  import type { Body } from "$lib/ts/backend/questions";
  import { QuestionState } from "./question-state.svelte";
  import PreviewPanel from "./PreviewPanel.svelte";
  import SourceRender from "./SourceRender.svelte";
  import "katex/dist/katex.min.css";
  import "./theme.css";
  let { value, token, attemptId }: { value: Body; token: string; attemptId?: string } = $props();
  const question = untrack(() => new QuestionState($state.snapshot(value), token, attemptId));
  onDestroy(() => question.dispose());
</script>

<div class="content-view"><PreviewPanel {question} /></div>
{#each question.items as item (item.id)}
  {#if item.type === "formula" || item.type === "mermaid"}
    <SourceRender
      kind={item.type}
      source={item.type === "formula" ? item.data.latex : item.data.source}
      onResult={(source, result) => question.setRendered(item.id, source, result)}
    />
  {/if}
{/each}
