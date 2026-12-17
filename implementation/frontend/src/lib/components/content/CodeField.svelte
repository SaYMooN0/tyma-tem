<script lang="ts">
  import { getContext, onMount } from "svelte";
  import { protectedContent } from "../session/protection";
  const protectedNow = getContext<(() => boolean) | undefined>(protectedContent);
  import { defaultKeymap, history, historyKeymap } from "@codemirror/commands";
  import { Compartment, EditorState, Transaction } from "@codemirror/state";
  import { EditorView, keymap, lineNumbers, placeholder } from "@codemirror/view";
  import { MoreHorizontalIcon } from "$lib/icons/ui";
  import EditorMenu from "./EditorMenu.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import { codeAppearance, languageExtension, languageIcons } from "./code-settings";
  import { codeExamples } from "./examples";
  import { tabSpaces } from "./text-entry";
  import { codeLanguages, languageLabels } from "./types";
  import type { CodeLanguage } from "./types";

  interface Props {
    value: string;
    language: CodeLanguage;
    onChange?: (value: string) => void;
    onLanguage?: (language: CodeLanguage) => void;
  }

  let { value, language, onChange, onLanguage }: Props = $props();
  let mount: HTMLDivElement;
  let editor = $state.raw<EditorView>();
  let languageMenuAnchor = $state<HTMLButtonElement>();
  let rowWidth = $state(0);
  const languageSlot = new Compartment();
  const buttonWidth = 28;
  const buttonGap = 2;
  const capacity = $derived(Math.floor((rowWidth + buttonGap) / (buttonWidth + buttonGap)));
  const directCount = $derived(capacity >= codeLanguages.length ? capacity : Math.max(0, capacity - 1));
  const visible = $derived.by(() => {
    const direct = codeLanguages.slice(0, directCount);
    if (direct.length && !direct.includes(language)) direct[direct.length - 1] = language;
    return direct;
  });
  const overflow = $derived(codeLanguages.filter((key) => !visible.includes(key)));

  function languageOptions(language: CodeLanguage, editable: boolean) {
    const syntax = languageExtension(language);
    if (!editable) return syntax;
    return [
      syntax,
      placeholder(() => {
        const example = document.createElement("span");
        example.textContent = codeExamples[language];
        return example;
      })
    ];
  }

  onMount(() => {
    const editable = Boolean(onChange);
    const root = !editable && protectedNow?.() && mount.attachShadow ? mount.attachShadow({ mode: "open" }) : undefined;
    const view = new EditorView({
      root,
      parent: root ?? mount,
      state: EditorState.create({
        doc: value,
        extensions: [
          codeAppearance,
          lineNumbers(),
          languageSlot.of(languageOptions(language, editable)),
          EditorState.readOnly.of(!editable),
          EditorView.editable.of(editable),
          EditorView.contentAttributes.of({ "aria-label": editable ? "Исходный код" : "Код" }),
          editable
            ? [
                history(),
                keymap.of([
                  {
                    key: "Tab",
                    run(view) {
                      view.dispatch(view.state.replaceSelection(tabSpaces), {
                        scrollIntoView: true,
                        userEvent: "input.type"
                      });
                      return true;
                    }
                  },
                  ...defaultKeymap,
                  ...historyKeymap
                ]),
                EditorView.contentAttributes.of({ "aria-placeholder": "Введите исходный код" }),
                EditorView.updateListener.of((update) => {
                  if (update.docChanged) onChange?.(update.state.doc.toString());
                })
              ]
            : EditorView.contentAttributes.of({ tabindex: "0" })
        ]
      })
    });
    editor = view;
    return () => view.destroy();
  });

  $effect(() => {
    editor?.dispatch({
      effects: languageSlot.reconfigure(languageOptions(language, Boolean(onChange)))
    });
  });

  $effect(() => {
    if (!editor || editor.state.doc.toString() === value) return;
    editor.dispatch({
      changes: { from: 0, to: editor.state.doc.length, insert: value },
      annotations: Transaction.addToHistory.of(false)
    });
  });

  function close(restoreFocus: boolean) {
    const anchor = languageMenuAnchor;
    languageMenuAnchor = undefined;
    if (restoreFocus) anchor?.focus({ preventScroll: true });
  }

  function openLanguageMenu(anchor: HTMLButtonElement) {
    if (languageMenuAnchor === anchor) close(true);
    else languageMenuAnchor = anchor;
  }
</script>

{#snippet languageIcon(key: CodeLanguage)}
  <img class="language-icon" src={languageIcons[key]} width="19" height="19" alt="" />
{/snippet}

{#if onLanguage}
  <div class="code-toolbar">
    <div
      class="languages"
      role="group"
      aria-label="Язык кода"
      bind:clientWidth={rowWidth}
      style:--language-width={`${buttonWidth}px`}
      style:--language-gap={`${buttonGap}px`}
    >
      {#each visible as key (key)}
        <button
          class="icon-button language"
          type="button"
          aria-label={languageLabels[key]}
          data-tooltip={languageLabels[key]}
          aria-pressed={key === language}
          onclick={() => onLanguage?.(key)}
        >
          {@render languageIcon(key)}
        </button>
      {/each}
      {#if overflow.length}
        <button
          class="icon-button language"
          type="button"
          aria-label="Другие языки"
          data-tooltip="Другие языки"
          aria-haspopup="menu"
          aria-expanded={Boolean(languageMenuAnchor)}
          onclick={(event) => openLanguageMenu(event.currentTarget)}
        >
          <Icon data={MoreHorizontalIcon} size={19} />
        </button>
      {/if}
    </div>
  </div>

  {#each languageMenuAnchor ? [languageMenuAnchor] : [] as anchor (anchor)}
    <EditorMenu {anchor} label="Другие языки" onClose={close}>
      {#each overflow as key (key)}
        <button
          class="menu-option"
          type="button"
          role="menuitemradio"
          aria-checked={key === language}
          onclick={() => {
            onLanguage?.(key);
            close(true);
          }}
        >
          {@render languageIcon(key)}{languageLabels[key]}
        </button>
      {/each}
    </EditorMenu>
  {/each}
{/if}

<div class="code-field" class:editable={Boolean(onChange)} bind:this={mount}></div>

<style>
  .code-toolbar {
    grid-area: tools;
    min-width: 0;
  }
  .languages {
    display: flex;
    gap: var(--language-gap);
    min-width: 0;
  }
  .language {
    flex: 0 0 var(--language-width);
    width: var(--language-width);
  }
  .language:nth-child(-n + 2)::after {
    left: 0;
    transform: none;
  }
  .language:nth-last-child(-n + 2):nth-child(n + 3)::after {
    right: 0;
    left: auto;
    transform: none;
  }
  .language[aria-pressed="true"] {
    background: var(--primary-tint);
    color: var(--primary);
  }
  .language-icon {
    object-fit: contain;
    display: block;
    flex: none;
  }
  .code-field {
    grid-column: 1 / -1;
    min-width: 0;
    overflow: hidden;
    border: 0.0625rem solid var(--border);
    border-radius: var(--radius-small);
  }
  .editable {
    height: 10.5rem;
    min-height: 5.25rem;
    resize: vertical;
  }
  .editable :global(.cm-editor) {
    height: 100%;
  }
  .editable :global(.cm-editor .cm-scroller) {
    max-height: none;
  }
  .editable :global(.cm-placeholder) {
    white-space: pre;
  }
  .editable:focus-within {
    border-color: var(--primary);
  }
</style>
