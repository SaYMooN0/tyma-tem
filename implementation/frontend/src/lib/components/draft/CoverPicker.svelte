<script lang="ts">
  import { coverFileError, coverImageTypes, presets, type Preset } from "$lib/ts/backend/questions";
  import { ChangeCoverIcon, CheckIcon, Image01Icon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import Dialog from "../Dialog.svelte";
  import CoverView from "./CoverView.svelte";
  import { isFile, sameCover, type CoverChoice } from "./main-form";

  interface Props {
    value: CoverChoice;
    saved: CoverChoice;
    token: string;
    error?: string;
  }

  let { value = $bindable(), token, saved, error }: Props = $props();
  const id = $props.id();
  const names = {
    hills: "Горы",
    orbit: "Орбита",
    waves: "Волны",
    steps: "Ступени",
    arches: "Арки",
    prism: "Призма",
    diamonds: "Ромбы"
  } satisfies Record<Preset, string>;

  let dialog: Dialog;
  let picker: HTMLInputElement;
  let choice = $state.raw<CoverChoice>();
  let custom = $state.raw<CoverChoice>();
  let checking = $state(false);
  let dragging = $state(false);
  let fileError = $state("");
  let generation = 0;

  function open() {
    choice = value;
    custom = [value, saved].find((cover) => isFile(cover) || cover.file);
    dialog.open();
  }

  function label(cover: CoverChoice) {
    if (isFile(cover)) return cover.name;
    return cover.file ? cover.file.fileName : names[cover.preset];
  }

  function choose(candidate: CoverChoice | undefined) {
    generation++;
    checking = false;
    fileError = "";
    choice = candidate;
  }

  function clear() {
    choose(undefined);
    custom = undefined;
    dragging = false;
  }

  async function select(files: FileList | null) {
    if (!files?.length) return;
    const file = files[0];
    const request = ++generation;
    fileError = files.length > 1 ? "Выберите одно изображение." : coverFileError(file);
    checking = !fileError;
    if (fileError) return;
    try {
      const bitmap = await createImageBitmap(file);
      bitmap.close();
      if (request === generation) custom = choice = file;
    } catch {
      if (request === generation) fileError = "Не получилось открыть изображение. Выберите другой файл.";
    } finally {
      if (request === generation) checking = false;
    }
  }

  function preventFileNavigation(event: DragEvent) {
    if (choice && !event.defaultPrevented && event.dataTransfer?.types.includes("Files")) {
      event.preventDefault();
      event.dataTransfer.dropEffect = "none";
    }
  }
</script>

<svelte:window ondragover={preventFileNavigation} ondrop={preventFileNavigation} />

<div class="cover">
  <h2>Обложка</h2>
  <CoverView {value} {token} />
  <button
    class="primary edit"
    type="button"
    data-invalid={!!error}
    aria-describedby={error ? id + "-error" : undefined}
    onclick={open}
  >
    <Icon data={ChangeCoverIcon} size={19} strokeWidth={1.5} />Изменить обложку
  </button>
  {#if error}<p id={id + "-error"} class="field-error" role="alert">{error}</p>{/if}
</div>

{#snippet tile(candidate: CoverChoice | undefined)}
  {@const name = candidate && label(candidate)}
  {@const selected = !!candidate && !!choice && sameCover(candidate, choice)}
  <button
    type="button"
    class="tile"
    class:drop={!candidate}
    aria-pressed={candidate ? selected : undefined}
    aria-label={name}
    aria-describedby={!candidate && fileError ? id + "-file-error" : undefined}
    onclick={() => (candidate ? choose(candidate) : picker.click())}
    title={name}
  >
    {#if candidate}
      <CoverView value={candidate} {token} />
      <span class="filename">{name}</span>
      {#if selected}<span class="check"><Icon data={CheckIcon} size={17} /></span>{/if}
    {:else}
      <Icon data={Image01Icon} size={24} strokeWidth={1.5} />
      <span>Выбрать файл или перетащить сюда</span>
      <small>PNG, JPEG, WebP, GIF или AVIF до 16 МиБ</small>
    {/if}
  </button>
{/snippet}

<Dialog bind:this={dialog} label="Обложка теста" width="65.75rem" seamless onclose={clear}>
  {#if choice}
    <div class="gallery">
      <div
        class="custom"
        role="group"
        aria-label="Своя обложка"
        ondragover={(event) => {
          if (!event.dataTransfer?.types.includes("Files")) return;
          event.preventDefault();
          event.dataTransfer.dropEffect = "copy";
          dragging = true;
        }}
        ondragleave={(event) => {
          if (!(event.relatedTarget instanceof Node && event.currentTarget.contains(event.relatedTarget)))
            dragging = false;
        }}
        ondrop={(event) => {
          event.preventDefault();
          dragging = false;
          void select(event.dataTransfer?.files ?? null);
        }}
      >
        {@render tile(custom)}
        {#if custom}
          <button
            type="button"
            class="replace"
            aria-describedby={fileError ? id + "-file-error" : undefined}
            onclick={() => picker.click()}>Заменить</button
          >
        {/if}
        {#if dragging || checking}
          <span class="status" role="status">{dragging ? "Отпустите файл здесь" : "Проверяем изображение…"}</span>
        {/if}
      </div>
      {#each presets as preset}
        {@render tile({ preset })}
      {/each}
    </div>
  {/if}
  <input
    hidden
    type="file"
    bind:this={picker}
    accept={coverImageTypes.join(",")}
    onchange={(event) => {
      void select(event.currentTarget.files);
      event.currentTarget.value = "";
    }}
  />

  {#snippet actions()}
    {#if fileError}<p id={id + "-file-error"} role="alert" class="field-error">{fileError}</p>{/if}
    <button type="button" onclick={() => dialog.close()}>Отмена</button>
    <button
      type="button"
      class="primary"
      disabled={!choice || checking || !!fileError}
      onclick={() => {
        if (choice) value = choice;
        dialog.close();
      }}>Применить</button
    >
  {/snippet}
</Dialog>

<style>
  .cover {
    display: grid;
    min-width: 0;
    gap: 1rem;
  }
  h2 {
    font-size: 1.375rem;
  }
  .edit {
    width: 100%;
    min-height: 2.75rem;
  }
  .gallery {
    display: grid;
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 0.75rem;
  }
  .custom {
    position: relative;
    display: grid;
    grid-template-columns: minmax(0, 1fr);
  }
  .tile {
    position: relative;
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.5rem;
    min-width: 0;
    padding: 0.25rem;
    border: 0.125rem solid transparent;
    border-radius: var(--radius-large);
    color: var(--text);
    font-weight: 500;
  }
  .tile[aria-pressed="true"] {
    border-color: var(--primary);
    background: var(--primary-tint);
    color: var(--primary);
  }
  .tile:focus-visible {
    outline-offset: 0.0625rem;
  }
  .filename {
    padding: 0 0.25rem 0.25rem;
    overflow: hidden;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .check {
    position: absolute;
    top: 0.875rem;
    right: 0.875rem;
    display: grid;
    place-items: center;
    width: 1.625rem;
    height: 1.625rem;
    border-radius: 50%;
    background: var(--surface);
    color: var(--primary);
  }
  .drop {
    place-content: center;
    justify-items: center;
    gap: 0.375rem;
    padding: 0.5rem;
    border: 1px dashed var(--primary-border);
    color: var(--primary);
    font-weight: 600;
    text-wrap: balance;
  }
  .drop small {
    font-weight: 400;
  }
  .replace {
    position: absolute;
    right: 0.375rem;
    bottom: 2.375rem;
    left: 0.375rem;
    min-height: 2rem;
    padding-block: 0.25rem;
    border: none;
    border-radius: 0 0 var(--radius-large) var(--radius-large);
    background: color-mix(in srgb, var(--text) 78%, transparent);
    color: white;
    opacity: 0;
    pointer-events: none;
  }
  .custom:is(:hover, :has(:focus-visible)) .replace {
    opacity: 1;
    pointer-events: auto;
  }
  .replace:enabled:hover,
  .replace:focus-visible {
    background: var(--primary);
  }
  .status {
    position: absolute;
    inset: 0;
    display: grid;
    place-items: center;
    padding: 0.5rem;
    border: 0.125rem dashed var(--primary);
    border-radius: var(--radius-large);
    background: var(--primary-tint);
    color: var(--primary);
    font-size: 0.875rem;
    font-weight: 600;
    text-align: center;
    pointer-events: none;
  }
  .field-error {
    margin-right: auto;
    font-size: 0.875rem;
    overflow-wrap: anywhere;
  }
  .cover .field-error {
    margin-top: -0.5rem;
  }
</style>
