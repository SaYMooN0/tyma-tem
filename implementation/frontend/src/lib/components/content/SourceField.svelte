<script lang="ts">
  import { formulaExample, mermaidExample } from "./examples";
  import { insertTextTab } from "./text-entry";
  import type { RenderedSource, SourceKind } from "./types";

  interface Props {
    kind: SourceKind;
    value: string;
    rendered: RenderedSource;
    onChange: (value: string) => void;
  }

  let { kind, value, rendered, onChange }: Props = $props();
  const label = $derived(kind === "formula" ? "Исходник LaTeX" : "Исходник Mermaid");
  const error = $derived(value.trim() && rendered.status === "error" ? rendered.message : "");
</script>

<textarea
  aria-label={label}
  spellcheck="false"
  rows={kind === "formula" ? 2 : 4}
  placeholder={kind === "formula" ? formulaExample : mermaidExample}
  aria-invalid={Boolean(error)}
  {value}
  onkeydown={insertTextTab}
  oninput={(event) => onChange(event.currentTarget.value)}
></textarea>
{#if error}<p class="error" role="status">{error}</p>{/if}

<style>
  textarea {
    display: block;
    width: 100%;
    min-height: 3rem;
    padding: 0.375rem 0.5rem;
    border: 0.0625rem solid var(--border);
    border-radius: var(--radius-small);
    background: var(--code-surface);
    font: 0.8125rem/1.5 var(--mono);
    resize: vertical;
  }
  textarea[aria-invalid="true"] {
    border-color: var(--danger);
  }
</style>
