<script lang="ts">
  import CodeField from "./CodeField.svelte";
  import FileField from "./FileField.svelte";
  import RichText from "./RichText.svelte";
  import SourceField from "./SourceField.svelte";
  import type { CodeLanguage, ContentItem, FileKind, RenderedSource } from "./types";

  interface Props {
    item: ContentItem;
    onChange: (item: ContentItem) => void;
    onSelect: (item: ContentItem<FileKind>, file: File) => void;
    urlFor: (item: ContentItem<FileKind>) => string | undefined;
    rendered: (id: string, source: string) => RenderedSource;
  }

  let { item, onChange, onSelect, urlFor, rendered }: Props = $props();

  function updateCode(code: string, language: CodeLanguage) {
    if (item.type === "code") onChange({ ...item, data: { code, language } });
  }
</script>

{#if item.type === "text"}
  <RichText
    html={item.data.html}
    onChange={(html) => {
      if (item.type === "text") onChange({ ...item, data: { html } });
    }}
  />
{:else if item.type === "code"}
  <CodeField
    value={item.data.code}
    language={item.data.language}
    onLanguage={(language) => {
      if (item.type === "code") updateCode(item.data.code, language);
    }}
    onChange={(code) => {
      if (item.type === "code") updateCode(code, item.data.language);
    }}
  />
{:else if item.type === "formula" || item.type === "mermaid"}
  {@const value = item.type === "formula" ? item.data.latex : item.data.source}
  <SourceField
    kind={item.type}
    {value}
    rendered={rendered(item.id, value)}
    onChange={(source) => {
      if (item.type === "formula") onChange({ ...item, data: { latex: source } });
      if (item.type === "mermaid") onChange({ ...item, data: { source } });
    }}
  />
{:else}
  <FileField
    kind={item.type}
    file={item.data.file}
    url={urlFor(item)}
    onSelect={(file) => {
      if (item.type === "image" || item.type === "audio" || item.type === "file") onSelect(item, file);
    }}
  />
{/if}
