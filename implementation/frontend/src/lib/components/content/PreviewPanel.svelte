<script lang="ts">
  import { getContext } from "svelte";
  import { protectedContent, shield } from "../session/protection";
  const protectedNow = getContext<(() => boolean) | undefined>(protectedContent);
  import { normalizeHtml } from "./tools";
  import DOMPurify from "dompurify";
  import katexStyles from "katex/dist/katex.min.css?inline";

  function mathOrDiagram(node: HTMLDivElement, value: { markup: string; diagram: boolean }) {
    const root = node.attachShadow({ mode: "open" });
    const style = document.createElement("style");
    const content = document.createElement("div");
    root.append(style, content);
    function render(next: typeof value) {
      style.textContent = next.diagram
        ? "svg{display:block;max-width:100%;height:auto;margin:0 auto}"
        : katexStyles + "\n.katex-display{overflow:hidden;margin-block:.3em;white-space:normal}";
      content.innerHTML = next.markup;
    }
    render(value);
    return { update: render };
  }
  import { ViewIcon } from "$lib/icons/ui";
  import CodeField from "./CodeField.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import LocalMedia from "./LocalMedia.svelte";
  import type { QuestionState } from "./question-state.svelte";

  interface Props {
    question: QuestionState;
  }
  let { question }: Props = $props();
</script>

{#if question.error}<p role="alert" class="error">
    {question.error} <button type="button" onclick={() => question.loadFiles()}>Повторить загрузку</button>
  </p>{/if}
{#if question.preview.length === 0}
  <div class="empty-state">
    <span class="empty-icon"><Icon data={ViewIcon} size={25} /></span>
    <strong>Вопрос пока пуст</strong>
    <p>Здесь появится содержимое, которое увидит студент.</p>
  </div>
{:else}
  <div class="preview-content">
    {#each question.preview as item (item.id)}
      <div class="preview-block" data-block-id={protectedNow?.() ? undefined : item.id}>
        {#if item.type === "text"}
          {#if protectedNow?.()}
            <div class="rendered-text" use:shield={{ html: normalizeHtml(item.data.html) }}></div>
          {:else}
            <div class="rendered-text">{@html normalizeHtml(item.data.html)}</div>
          {/if}
        {:else if item.type === "code"}
          <CodeField value={item.data.code} language={item.data.language} />
        {:else if item.type === "formula" || item.type === "mermaid"}
          {@const source = item.type === "formula" ? item.data.latex : item.data.source}
          {@const result = question.getRendered(item.id, source)}
          {#if result.status === "ready"}
            {@const markup = DOMPurify.sanitize(result.html, {
              USE_PROFILES: { html: true, svg: true, svgFilters: true, mathMl: true }
            })}
            {#if protectedNow?.()}
              <div class="rendered-source" use:mathOrDiagram={{ markup, diagram: item.type === "mermaid" }}></div>
            {:else}
              <div class="rendered-source" class:diagram={item.type === "mermaid"}>{@html markup}</div>
            {/if}
          {:else if result.status === "error"}
            <p class="source-fallback">
              {item.type === "formula"
                ? "Формулу пока не удалось отобразить."
                : "Диаграмму пока не удалось отобразить."}
            </p>
          {:else}
            <p class="source-fallback" role="status">
              Строим {item.type === "formula" ? "формулу" : "диаграмму"}…
            </p>
          {/if}
        {:else if item.data.file}
          {@const url = question.urlFor(item)}
          {#if url}
            {#key url}<LocalMedia kind={item.type} file={item.data.file} {url} />{/key}
          {/if}
        {/if}
      </div>
    {/each}
  </div>
{/if}

<style>
  .preview-content {
    display: grid;
    gap: 0.625rem;
    max-width: var(--preview-content-width);
    margin: 0 auto;
  }
  .preview-block {
    min-width: 0;
  }
  .rendered-source {
    min-width: 0;
    overflow: hidden;
  }
  .rendered-source :global(.katex-display) {
    overflow: hidden;
    margin-block: 0.3em;
    white-space: normal;
  }
  .diagram :global(svg) {
    display: block;
    max-width: 100%;
    height: auto;
    margin: 0 auto;
  }
  .source-fallback {
    padding: 0.375rem 0.5rem;
    margin: 0;
    border: 0.0625rem dashed var(--border);
    border-radius: var(--radius-small);
    background: var(--code-surface);
    color: var(--muted);
  }
</style>
