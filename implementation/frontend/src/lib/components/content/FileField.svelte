<script lang="ts">
  import { File01Icon } from "$lib/icons/ui";
  import { fileSize } from "./file-registry";
  import Icon from "$lib/components/Icon.svelte";
  import LocalMedia from "./LocalMedia.svelte";
  import type { FileKind, FileReference } from "./types";

  interface Props {
    kind: FileKind;
    file: FileReference | null;
    url: string | undefined;
    onSelect: (file: File) => void;
  }

  let { kind, file, url, onSelect }: Props = $props();
  let picker: HTMLInputElement;
  let hovering = $state(false);
  let error = $state("");
  const instructions = {
    image: "Перетащите изображение сюда",
    audio: "Перетащите аудиофайл сюда",
    file: "Перетащите файл сюда"
  };

  function select(files: FileList | null) {
    if (!files?.length) return;
    if (files.length > 1) {
      error = "В один блок можно добавить один файл.";
      return;
    }
    const selected = files[0];
    if (kind !== "file" && !selected.type.startsWith(kind + "/")) {
      error = kind === "image" ? "Выберите файл изображения." : "Выберите аудиофайл.";
      return;
    }
    error = "";
    onSelect(selected);
  }
</script>

<!-- svelte-ignore a11y_no_static_element_interactions (The file picker provides keyboard access.) -->
<div
  class="drop-area"
  class:hovering
  ondragover={(event) => {
    if (!event.dataTransfer?.types.includes("Files")) return;
    event.preventDefault();
    event.dataTransfer.dropEffect = "copy";
    hovering = true;
  }}
  ondragleave={(event) => {
    if (!(event.relatedTarget instanceof Node && event.currentTarget.contains(event.relatedTarget))) hovering = false;
  }}
  ondrop={(event) => {
    event.preventDefault();
    hovering = false;
    select(event.dataTransfer?.files ?? null);
  }}
>
  <div class="file-field">
    <Icon data={File01Icon} size={20} />
    <div class="details">
      <strong>{file?.fileName ?? instructions[kind]}</strong>
      {#if file}<small>{fileSize(file.size)}</small>{/if}
    </div>
    <input
      type="file"
      hidden
      bind:this={picker}
      accept={kind === "file" ? undefined : `${kind}/*`}
      onchange={(event) => {
        select(event.currentTarget.files);
        event.currentTarget.value = "";
      }}
    />
    <button class="subtle-button" type="button" onclick={() => picker.click()}>
      {file ? "Заменить файл" : "Выбрать файл"}
    </button>
  </div>
  {#if file && url && kind !== "file"}
    <div class="media">
      {#key url}
        <LocalMedia {kind} {file} {url} editing />
      {/key}
    </div>
  {/if}

  {#if error}<p class="error" role="alert">{error}</p>{/if}
</div>

<style>
  .hovering .file-field {
    border-color: var(--primary);
    background: var(--primary-tint);
    color: var(--primary);
  }
  .file-field {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.5rem;
    padding: 0.625rem;
    border: 0.0625rem dashed var(--border-strong);
    border-radius: var(--radius-small);
    background: var(--code-surface);
  }
  .details {
    flex: 1 1 6.5625rem;
    min-width: 0;
    font-size: 0.8125rem;
    overflow-wrap: anywhere;
  }
  small {
    display: block;
    color: var(--muted);
  }
  .media {
    margin-top: 0.5rem;
  }
  .media:empty {
    margin-top: 0;
  }
</style>
