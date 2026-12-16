<script lang="ts">
  import type { Snippet } from "svelte";
  import { onDestroy, tick, untrack } from "svelte";
  import { Edit02Icon, SourceCodeIcon, ViewIcon } from "$lib/icons/ui";
  import "katex/dist/katex.min.css";
  import "./theme.css";
  import EditorPanel from "./EditorPanel.svelte";
  import Switch from "../Switch.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import PanelDivider from "./PanelDivider.svelte";
  import PreviewPanel from "./PreviewPanel.svelte";
  import SourceRender from "./SourceRender.svelte";
  import { blockIcons } from "./block-icons";
  import { panelLabels, panelOrder, PanelLayout } from "./panel-layout.svelte";
  import type { Panel } from "./panel-layout.svelte";
  import { QuestionState } from "./question-state.svelte";
  import { blockLabels } from "./types";
  import { ViewNavigation, type ViewPosition } from "./view-navigation";

  import type { Question } from "$lib/ts/backend/questions";
  import type { ContentItem } from "./types";
  let {
    value,
    token,
    change,
    answers,
    sample,
    linked = $bindable(true),
    pending = $bindable(0)
  }: {
    answers: Snippet;
    sample: Snippet;
    linked?: boolean;
    value: Question;
    token: string;
    change: (items: ContentItem[]) => void;
    pending?: number;
  } = $props();
  const question = untrack(() => new QuestionState($state.snapshot(value), token, undefined, (items) => change(items)));
  $effect(() => {
    pending = question.pending;
  });
  const layout = new PanelLayout();
  // Keep the user's desktop panel arrangement when switching to a narrow viewport.
  const compact = $derived(layout.width > 0 && layout.width < 720);
  let singlePanel = $state<Panel>("editor");
  const panels = $derived(compact ? [singlePanel] : layout.visible);
  const navigation = new ViewNavigation();
  const panelIcons = { editor: Edit02Icon, preview: ViewIcon, json: SourceCodeIcon };
  let editorScroll = $state<HTMLDivElement>();
  let previewScroll = $state<HTMLDivElement>();
  let mapScroll = $state<HTMLElement>();

  let activeId = $state("initial-text");
  const currentId = $derived(question.items.some((item) => item.id === activeId) ? activeId : question.items[0]?.id);
  let mapLabel = $state<{ text: string; top: number; left: number }>();
  let navigationRequest = 0;
  const positions: Partial<Record<"editor" | "preview", ViewPosition>> = {};

  function alignPreview(id: string) {
    if (!previewScroll) return;
    const observed = editorScroll && navigation.read(editorScroll);
    positions.preview = observed?.id === id ? observed : { id, fraction: 0 };
    navigation.align(previewScroll, positions.preview, question.items);
    if (editorScroll) navigation.alignCodeScrolls(editorScroll, previewScroll);
  }

  function answersField(selector: string) {
    const node = editorScroll?.querySelector<HTMLElement>(".response");
    const control =
      node?.querySelector<HTMLElement>(selector) ?? node?.querySelector<HTMLElement>("input,select,button");
    control?.focus({ preventScroll: true });
    (control ?? node)?.scrollIntoView({ block: "center", inline: "nearest" });
  }
  export async function focusIssue(path: string) {
    if (!panels.includes("editor")) await togglePanel("editor");
    if (/choices|items|categories|expectedAnswer|gradingRule/.test(path) && !path.includes("contentItems")) {
      const field = path.includes("gradingRule")
        ? "[data-grading] input[type=text], [data-grading] input:checked"
        : path.includes("expectedAnswer")
          ? "input[type=radio], input[type=checkbox]:not([name]), .assignment select"
          : path.includes("items")
            ? ".assignment input"
            : ".field input:placeholder-shown";
      answersField(field);
    } else {
      const index = Number(path.match(/contentItems[.\[]+(\d+)/)?.[1] ?? 0);
      const item = question.items[index] ?? question.items[0];
      if (item) await goToBlock(item.id);
      else editorScroll?.querySelector("button")?.focus();
    }
  }

  async function togglePanel(panel: Panel) {
    if (compact) {
      singlePanel = panel;
      await tick();
      return;
    }
    const showing = !panels.includes(panel);
    // A short preview may fit entirely even when the editor is scrolled far down.
    // Keep each pane's own anchor while hidden, until a linked scroll supersedes it.
    if (editorScroll?.clientHeight) positions.editor = navigation.read(editorScroll);
    if (previewScroll?.clientHeight) positions.preview = navigation.read(previewScroll);
    layout.toggle(panel);
    await tick();
    if (editorScroll && positions.editor) navigation.align(editorScroll, positions.editor, question.items);
    if (previewScroll && positions.preview) navigation.align(previewScroll, positions.preview, question.items);
    if (linked && showing && editorScroll && previewScroll) {
      if (panel === "editor") navigation.alignCodeScrolls(previewScroll, editorScroll);
      if (panel === "preview") navigation.alignCodeScrolls(editorScroll, previewScroll);
    }
  }

  function handleScroll(from: "editor" | "preview", pane: HTMLElement, target: EventTarget | null) {
    const other = compact ? undefined : from === "editor" ? previewScroll : editorScroll;
    if (target !== pane) {
      if (linked && other && target instanceof HTMLElement && target.matches(".cm-scroller"))
        navigation.syncCodeScroll(target, other);
      return;
    }
    const position = navigation.fromScroll(pane);
    if (!position) return;
    if (from === "editor" || linked) activeId = position.id;
    if (linked && other) {
      positions[from === "editor" ? "preview" : "editor"] = position;
      navigation.align(other, position, question.items);
    }
  }

  async function goToBlock(id: string) {
    const request = ++navigationRequest;
    activeId = id;
    const showingEditor = !panels.includes("editor");
    if (showingEditor) {
      if (compact) singlePanel = "editor";
      else layout.toggle("editor");
    }
    await tick();
    if (request !== navigationRequest || !editorScroll) return;
    navigation.focus(editorScroll, id);
    if (!compact && linked && previewScroll) {
      positions.preview = { id, fraction: 0 };
      navigation.align(previewScroll, positions.preview, question.items);
      if (showingEditor) navigation.alignCodeScrolls(previewScroll, editorScroll);
    }
  }

  function showMapLabel(anchor: HTMLButtonElement, text: string) {
    const rect = anchor.getBoundingClientRect();
    mapLabel = { text, top: rect.top + rect.height / 2, left: rect.left - 6 };
  }

  $effect(() => {
    const id = question.focusTarget;
    if (id) untrack(() => void goToBlock(id));
  });

  $effect(() => {
    const id = currentId;
    const map = mapScroll;
    if (!id || !map) return;
    void tick().then(() => {
      if (map.matches(":hover")) return;
      const item = map.querySelector(`[data-map-id="${id}"]`);
      if (!item) return;
      const view = map.getBoundingClientRect();
      const bounds = item.getBoundingClientRect();
      if (bounds.top < view.top) map.scrollTop -= view.top - bounds.top + 2;
      else if (bounds.bottom > view.bottom) map.scrollTop += bounds.bottom - view.bottom + 2;
    });
  });

  onDestroy(() => question.dispose());
</script>

<div class="page" class:compact>
  <div class="work-area">
    <div class="workspace" bind:clientWidth={layout.width}>
      {#each panelOrder as panel (panel)}
        {@const index = panels.indexOf(panel)}
        {#if index > 0}
          <PanelDivider {layout} index={index - 1} />
        {/if}
        <section
          class="panel"
          hidden={index < 0}
          aria-labelledby={`heading-${panel}`}
          style:flex-grow={layout.widths[index] || 1}
        >
          <header class="panel-header">
            <Icon data={panelIcons[panel]} size={17} />
            <h2 id={`heading-${panel}`}>{panelLabels[panel]}</h2>
            {#if panel === "editor"}
              <button
                type="button"
                class="jump"
                onclick={() => answersField(".field input, [data-grading] input:checked")}>К ответам</button
              >
            {/if}
          </header>
          {#if panel === "editor"}
            <div
              class="panel-scroll editor-scroll"
              bind:this={editorScroll}
              onscrollcapture={(event) => handleScroll("editor", event.currentTarget, event.target)}
            >
              <EditorPanel
                {question}
                visible={index >= 0}
                onBlockFocus={(id) => (activeId = id)}
                onNavigate={goToBlock}
              />
              <div class="response">{@render answers()}</div>
            </div>
          {:else if panel === "preview"}
            <div
              class="panel-scroll preview-scroll"
              bind:this={previewScroll}
              onscrollcapture={(event) => handleScroll("preview", event.currentTarget, event.target)}
            >
              <div class="content-view"><PreviewPanel {question} /></div>
              <div class="response">{@render sample()}</div>
            </div>
          {:else}
            <!-- svelte-ignore a11y_no_noninteractive_tabindex (The read-only JSON region must be keyboard-scrollable.) -->
            <div class="panel-scroll json-scroll" tabindex="0" role="region" aria-label="Данные вопроса в JSON">
              <pre><code>{JSON.stringify({ ...value, contentItems: question.items }, null, 2)}</code></pre>
            </div>
          {/if}
        </section>
      {/each}
    </div>
    <nav
      class="minimap content-view"
      aria-label="Структура вопроса"
      bind:this={mapScroll}
      onscroll={() => (mapLabel = undefined)}
    >
      {#if question.items.length}
        <ol>
          {#each question.items as item, index (item.id)}
            {@const label = `${index + 1}. ${blockLabels[item.type]}`}
            <li>
              <button
                class="icon-button"
                type="button"
                aria-label={label}
                data-map-id={item.id}
                aria-current={currentId === item.id ? "location" : undefined}
                onpointerenter={(event) => showMapLabel(event.currentTarget, label)}
                onpointerleave={() => (mapLabel = undefined)}
                onfocus={(event) => showMapLabel(event.currentTarget, label)}
                onblur={() => (mapLabel = undefined)}
                onclick={() => {
                  mapLabel = undefined;
                  void goToBlock(item.id);
                }}
              >
                <Icon data={blockIcons[item.type]} size={17} />
              </button>
            </li>
          {/each}
        </ol>
      {:else}
        <span class="map-empty" title="Блоков пока нет" aria-label="Блоков пока нет">—</span>
      {/if}
    </nav>
  </div>
  {#if mapLabel}
    <span class="map-label" aria-hidden="true" style:top={`${mapLabel.top}px`} style:left={`${mapLabel.left}px`}
      >{mapLabel.text}</span
    >
  {/if}

  <footer>
    {#if question.pending}<span role="status">Загружаем файлы…</span
      >{/if}{#if question.error && !panels.includes("preview")}<span role="alert" class="error">{question.error}</span
      >{/if}
    <div class="panel-options" role="group" aria-label="Панели и прокрутка">
      {#if !compact}<Switch
          stable
          label="Связать прокрутку"
          disabled={!panels.includes("editor") || !panels.includes("preview")}
          bind:checked={
            () => linked,
            (on) => {
              linked = on;
              if (on && currentId) alignPreview(currentId);
            }
          }
        />
      {/if}
      <div class="panels">
        {#each panelOrder as panel (panel)}
          {@const checked = panels.includes(panel)}
          <button
            type="button"
            aria-pressed={checked}
            disabled={checked && panels.length === 1}
            onclick={() => togglePanel(panel)}
          >
            <Icon data={panelIcons[panel]} size={18} />{panelLabels[panel]}
          </button>
        {/each}
      </div>
    </div>
  </footer>
</div>

{#each question.items as item (item.id)}
  {#if item.type === "formula" || item.type === "mermaid"}
    <SourceRender
      kind={item.type}
      source={item.type === "formula" ? item.data.latex : item.data.source}
      onResult={(source, result) => question.setRendered(item.id, source, result)}
    />
  {/if}
{/each}

<style>
  .page {
    display: grid;
    grid-template-rows: minmax(0, 1fr) auto;
    gap: 0.5rem;
    height: 100%;
    min-height: 0;
    min-width: 0;
  }
  .response {
    margin-top: 1rem;
    padding-top: 1rem;
    border-top: 1px solid var(--border);
  }
  .work-area {
    --editor-content-width: none;
    --preview-content-width: none;
    --map-width: clamp(2.25rem, 4vw, 3.125rem);
    --work-gap: 0.3125rem;
    --panel-padding: 0.875rem;
    display: grid;
    grid-template-columns: minmax(0, 1fr) var(--map-width);
    gap: var(--work-gap);
    min-height: 0;
  }
  .workspace {
    display: flex;
    min-width: 0;
    min-height: 0;
  }
  .panel {
    display: flex;
    flex: 1 1 0;
    flex-direction: column;
    min-width: 0;
    min-height: 0;
    border: 0.0625rem solid var(--border);
    border-radius: var(--radius);
    background: var(--surface);
    container-type: inline-size;
  }
  .panel-header {
    display: flex;
    align-items: center;
    gap: 0.5rem;
    min-height: 2.5rem;
    padding: 0.3125rem clamp(0.375rem, 3cqw, 0.8125rem);
    border-bottom: 0.0625rem solid var(--border);
    color: var(--primary);
  }
  h2 {
    min-width: 0;
    margin: 0;
    color: var(--text);
    font-size: 0.875rem;
    font-weight: 600;
    overflow-wrap: anywhere;
  }
  .jump {
    min-height: 1.75rem;
    padding: 0.25rem 0.5rem;
    margin-left: auto;
    border: 0;
    font-size: 0.8125rem;
    font-weight: 550;
  }
  .panel-scroll {
    flex: 1;
    min-height: 0;
    overflow: hidden auto;
    padding: clamp(0.375rem, 2.6cqw, var(--panel-padding));
    border-radius: 0 0 var(--radius) var(--radius);
    scrollbar-width: thin;
    overscroll-behavior: contain;
    overflow-anchor: none;
  }
  .editor-scroll {
    padding-top: 0;
    background: var(--surface);
  }
  .json-scroll {
    overflow: auto;
    background: var(--code-surface);
  }
  .minimap {
    align-self: center;
    max-height: 100%;
    overflow: hidden auto;
    padding: 0.25rem 0.125rem;
    overscroll-behavior: contain;
    scrollbar-width: thin;
  }
  .minimap ol {
    position: relative;
    display: grid;
    justify-items: center;
    gap: 0.375rem;
    padding: 0.125rem;
    margin: 0;
    list-style: none;
  }
  .minimap ol::before {
    position: absolute;
    inset: 0.625rem auto;
    width: 0.0625rem;
    background: var(--border-strong);
    content: "";
    pointer-events: none;
  }
  .minimap li {
    position: relative;
  }
  .minimap button {
    border-radius: 50%;
    width: 1.75rem;
    height: 1.75rem;
    border: 0.0625rem solid var(--border);
    background: var(--surface);
  }
  .minimap button[aria-current] {
    background: var(--primary);
    border-color: var(--primary);
    color: var(--surface);
  }
  .minimap button:hover {
    border-color: var(--accent-light);
    background: var(--primary-tint);
    color: var(--primary);
  }
  .map-empty {
    display: block;
    color: var(--muted);
    text-align: center;
  }
  .map-label {
    position: fixed;
    z-index: 3;
    max-width: calc(100vw - 3.5rem);
    padding: 0.25rem 0.4375rem;
    border-radius: var(--radius-small);
    background: var(--text);
    color: var(--surface);
    font-size: 0.75rem;
    pointer-events: none;
    transform: translate(-100%, -50%);
  }
  pre {
    white-space: pre-wrap;
    overflow-wrap: anywhere;
    padding: 0 0.25rem 0.5rem 0;
    margin: 0;
    color: var(--text);
    font: 0.8125rem/1.65 var(--mono);
  }
  footer,
  .panel-options,
  .panels {
    display: flex;
    align-items: center;
    gap: 1rem;
    justify-content: flex-end;
  }
  footer {
    min-height: 3.75rem;
    overflow: auto;
    scrollbar-width: thin;
  }
  .panel-options {
    white-space: nowrap;
    margin-right: calc(var(--map-width, 3.125rem) + 0.3125rem);
  }
  .panels {
    gap: 0.25rem;
    padding: 0.25rem;
    background: var(--editor-surface);
    border-radius: var(--radius-large);
  }
  .panels button {
    color: var(--muted);
    background: transparent;
    border: none;
    min-height: 2.25rem;
    font-weight: 550;
  }
  .panels button[aria-pressed="true"] {
    color: var(--surface);
    background: var(--primary);
    opacity: 1;
  }
  .panels button[aria-pressed="true"]:enabled:hover {
    background: var(--primary-hover);
  }
  .panels button:not(:disabled):active {
    transform: none;
  }
  .panels button[aria-pressed="true"]:focus-visible {
    outline-color: var(--surface);
  }
  .compact footer {
    flex-wrap: wrap;
    min-height: 3rem;
    gap: 0.25rem;
  }
  .compact .panel-options,
  .compact .panels {
    width: 100%;
    margin: 0;
  }
  .compact .panels button {
    flex: 1;
    gap: 0.25rem;
    min-height: 2.5rem;
    padding-inline: 0.25rem;
  }
  @container (width < 24rem) {
    .compact .panels button :global(svg) {
      display: none;
    }
  }
</style>
