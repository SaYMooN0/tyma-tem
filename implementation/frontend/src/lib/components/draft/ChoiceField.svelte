<script lang="ts">
  import { untrack, onDestroy } from "svelte";
  import type { Choice } from "$lib/ts/backend/questions";
  import { blockLabels, newBlock, type ContentItem } from "../content/types";
  import { QuestionState } from "../content/question-state.svelte";
  import { normalizeHtml } from "../content/tools";
  import BlockFields from "../content/BlockFields.svelte";
  import SourceRender from "../content/SourceRender.svelte";
  const types = ["text", "image", "formula", "mermaid", "code"] as const;
  let {
    option = $bindable(),
    token,
    label,
    upload
  }: { option: Choice; token: string; label: string; upload: (delta: number) => void } = $props();
  function update(block: ContentItem) {
    option.block = block;
    if (block.type === "text") {
      const node = document.createElement("div");
      node.innerHTML = normalizeHtml(block.data.html);
      option.text = (node.textContent ?? "").trim().slice(0, 800);
    } else if (block.type === "image") option.text = block.data.file?.fileName ?? "";
    else if (block.type === "formula") option.text = block.data.latex.slice(0, 800);
    else if (block.type === "code") option.text = block.data.code.slice(0, 800);
    else if (block.type === "mermaid") option.text = block.data.source.slice(0, 800);
  }
  const editor = untrack(
    () =>
      new QuestionState(
        { content: option.text, contentItems: option.block ? [$state.snapshot(option.block)] : null },
        token,
        undefined,
        (items) => update(items[0])
      )
  );
  onDestroy(() => editor.dispose());
  const block = $derived(editor.items[0]);
  function switchType(type: string) {
    if (type === "plain") {
      option.block = null;
      const paragraph = document.createElement("p");
      paragraph.textContent = option.text;
      editor.items = [{ id: block.id, type: "text", data: { html: paragraph.outerHTML } }];
      return;
    }
    const kind = types.find((t) => t === type);
    if (!kind) return;
    const item = kind === "text" && !option.block ? editor.items[0] : newBlock(kind);
    if (!option.block) {
      if (item.type === "code") item.data.code = option.text;
      if (item.type === "formula") item.data.latex = option.text;
      if (item.type === "mermaid") item.data.source = option.text;
    }
    editor.items = [item];
    update(item);
  }
</script>

<div class="field">
  {#if !option.block}
    <input
      aria-label={label}
      placeholder={label}
      maxlength="800"
      bind:value={option.text}
      oninput={(event) => {
        const p = document.createElement("p");
        p.textContent = event.currentTarget.value;
        editor.items = [{ id: block.id, type: "text", data: { html: p.outerHTML } }];
      }}
    />
  {/if}
  <select
    aria-label={"Формат · " + label}
    value={option.block?.type ?? "plain"}
    disabled={!!editor.pending}
    onchange={(event) => switchType(event.currentTarget.value)}
  >
    <option value="plain">Текст</option>
    {#each types as type}<option value={type}>{type === "text" ? "Форматирование" : blockLabels[type]}</option>{/each}
  </select>
  {#if option.block}
    <div class="content-view">
      {#key block.id}
        <BlockFields
          item={block}
          onChange={(item) => editor.update(item)}
          onSelect={async (item, file) => {
            upload(1);
            try {
              await editor.selectFile(item, file);
            } finally {
              upload(-1);
            }
          }}
          urlFor={(item) => editor.urlFor(item)}
          rendered={(id, source) => editor.getRendered(id, source)}
        />
      {/key}
      {#if block.type === "formula" || block.type === "mermaid"}
        <SourceRender
          kind={block.type}
          source={block.type === "formula" ? block.data.latex : block.data.source}
          onResult={(source, result) => editor.setRendered(block.id, source, result)}
        />
      {/if}
      {#if editor.error}<p class="error" role="alert">{editor.error}</p>{/if}
    </div>
  {/if}
</div>

<style>
  .field {
    display: flex;
    flex: 1;
    align-items: start;
    gap: 0.5rem;
    min-width: 0;
    flex-wrap: wrap;
  }
  .field select {
    width: 9.5rem;
    font-size: 0.875rem;
    padding-inline: 0.375rem;
  }
  .field input {
    flex: 1;
    min-width: min(8rem, 100%);
  }
  @container (width < 32rem) {
    .field select {
      width: 7rem;
    }
  }
  .content-view {
    width: 100%;
    min-width: 0;
  }
</style>
