<script lang="ts">
  import { Download01Icon, File01Icon } from "$lib/icons/ui";
  import { fileSize } from "./file-registry";
  import Icon from "$lib/components/Icon.svelte";
  import type { FileKind, FileReference } from "./types";

  interface Props {
    kind: FileKind;
    file: FileReference;
    url: string;
    editing?: boolean;
  }

  let { kind, file, url, editing = false }: Props = $props();
  let failed = $state("");
</script>

{#if failed === url}
  <p class="error" role="status">
    {kind === "image" ? "Не удалось открыть изображение." : "Не удалось воспроизвести аудио."}
    Замените файл в редакторе.
  </p>
{:else if kind === "image"}
  <img src={url} alt={file.fileName} onerror={() => (failed = url)} />
{:else if kind === "audio"}
  <!-- svelte-ignore a11y_media_has_caption (Local audio has no separate caption track.) -->
  <audio
    src={url}
    controls={!editing}
    preload={editing ? "metadata" : "none"}
    aria-label={file.fileName}
    hidden={editing}
    onerror={() => (failed = url)}
  ></audio>
{:else if !editing}
  <a class="attachment" href={url} download={file.fileName}>
    <Icon data={File01Icon} size={19} />
    <span>
      <strong>{file.fileName}</strong>
      <small>{fileSize(file.size)}</small>
    </span>
    <Icon data={Download01Icon} size={18} />
  </a>
{/if}

<style>
  img {
    display: block;
    max-width: 100%;
    max-height: 60vh;
    border-radius: var(--radius-small);
    object-fit: contain;
  }
  audio {
    width: 100%;
    max-width: 100%;
  }
  .attachment {
    display: grid;
    grid-template-columns: auto minmax(0, 1fr) auto;
    align-items: center;
    gap: 0.5625rem;
    padding: 0.5625rem 0.625rem;
    border: 0.0625rem solid var(--border);
    border-radius: var(--radius-small);
    color: var(--primary);
    text-decoration: none;
  }
  .attachment:hover {
    background: var(--primary-tint);
  }
  .attachment strong {
    font-size: 0.8125rem;
    overflow-wrap: anywhere;
  }
  .attachment small {
    display: block;
    color: var(--muted);
  }
</style>
