<script lang="ts">
  import { onMount } from "svelte";
  import { Heading01Icon, Heading02Icon, Heading03Icon, MoreHorizontalIcon, Link01Icon } from "$lib/icons/ui";
  import { Editor } from "@tiptap/core";
  import EditorMenu from "./EditorMenu.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import { insertTextTab, isTextTab, tabSpaces } from "./text-entry";
  import { headingLevels, linkAddress, normalizeHtml, safeLinkAttributes, textExtensions, tools } from "./tools";

  interface Props {
    html: string;
    onChange: (html: string) => void;
  }

  let { html, onChange }: Props = $props();
  let mount: HTMLDivElement;
  let editor = $state.raw<Editor>();
  let revision = $state(0);
  let linkAnchor = $state.raw<HTMLButtonElement>();
  let linkUrl = $state("");
  let linkText = $state("");
  let linkError = $state("");
  let existingLink = $state(false);
  let showLinkText = $state(false);
  let selection = { from: 0, to: 0 };
  const headingIcons = { 1: Heading01Icon, 2: Heading02Icon, 3: Heading03Icon };
  const toolWidth = 28;
  const toolGap = 2;
  let toolbarWidth = $state(0);
  let moreAnchor = $state<HTMLButtonElement>();
  const actions = [
    ...tools,
    {
      mark: "link",
      label: "Ссылка",
      icon: Link01Icon,
      run: (_editor: Editor, anchor: HTMLButtonElement) => openLink(anchor)
    },
    ...headingLevels.map((level) => ({
      mark: "heading" + level,
      label: "Заголовок " + level,
      icon: headingIcons[level],
      run: (editor: Editor) => editor.chain().focus(undefined, { scrollIntoView: false }).toggleHeading({ level }).run()
    }))
  ];
  const active = $derived.by(() => {
    void revision;
    const marks = new Set([...tools.map(({ mark }) => mark), "link"].filter((mark) => editor?.isActive(mark)));
    for (const level of headingLevels) {
      if (editor?.isActive("heading", { level })) marks.add("heading" + level);
    }
    return marks;
  });
  const capacity = $derived(Math.floor((toolbarWidth + toolGap) / (toolWidth + toolGap)));
  const directCount = $derived(capacity >= actions.length ? actions.length : Math.max(0, capacity - 1));
  const hiddenActions = $derived(actions.slice(directCount));

  function closeMore(restoreFocus: boolean) {
    if (restoreFocus) moreAnchor?.focus({ preventScroll: true });
    moreAnchor = undefined;
  }

  onMount(() => {
    const instance = new Editor({
      element: mount,
      content: html,
      parseOptions: { preserveWhitespace: true },
      extensions: textExtensions(),
      editorProps: {
        handleKeyDown(view, event) {
          if (!isTextTab(event)) return false;
          view.dispatch(view.state.tr.insertText(tabSpaces).scrollIntoView());
          return true;
        },
        attributes: {
          role: "textbox",
          "aria-multiline": "true",
          "aria-label": "Текст вопроса",
          "aria-placeholder": "Введите вопрос"
        }
      },
      onUpdate: ({ editor }) => onChange(normalizeHtml(editor.getHTML())),
      onTransaction: () => {
        revision += 1;
      }
    });
    editor = instance;
    return () => instance.destroy();
  });

  function openLink(anchor: HTMLButtonElement) {
    if (!editor) return;
    if (linkAnchor === anchor) return close(true);
    const { from, to } = editor.state.selection;
    selection = { from, to };
    const href: unknown = editor.isActive("link") ? editor.getAttributes("link").href : undefined;
    existingLink = typeof href === "string" && Boolean(href);
    linkUrl = typeof href === "string" ? href : "";
    linkText = "";
    linkError = "";
    showLinkText = from === to && !existingLink;
    linkAnchor = anchor;
  }

  function close(restoreFocus: boolean) {
    linkAnchor = undefined;
    if (restoreFocus) editor?.chain().setTextSelection(selection).focus().run();
  }

  function applyLink(event: SubmitEvent) {
    event.preventDefault();
    if (!editor) return;
    const href = linkAddress(linkUrl);
    if (!href) {
      linkError = "Введите действительный адрес HTTP, HTTPS или mailto.";
      return;
    }
    const command = editor.chain().setTextSelection(selection);
    const attrs = { ...safeLinkAttributes, href };
    if (showLinkText) {
      const text = linkText.trim();
      if (!text) {
        linkError = "Введите текст ссылки.";
        return;
      }
      command
        .insertContent({ type: "text", text, marks: [{ type: "link", attrs }] })
        .focus()
        .run();
    } else {
      if (existingLink && selection.from === selection.to) command.extendMarkRange("link");
      command.setLink(attrs).focus().run();
    }
    close(false);
  }

  function removeLink() {
    editor?.chain().setTextSelection(selection).extendMarkRange("link").unsetLink().focus().run();
    close(false);
  }
</script>

<div
  class="toolbar"
  role="group"
  aria-label="Форматирование текста"
  bind:clientWidth={toolbarWidth}
  style:--tool-width={toolWidth + "px"}
  style:--tool-gap={toolGap + "px"}
>
  {#each actions.slice(0, directCount) as action (action.mark)}
    <button
      class="icon-button"
      type="button"
      title={action.label}
      aria-label={action.label}
      aria-pressed={active.has(action.mark)}
      aria-haspopup={action.mark === "link" ? "dialog" : undefined}
      aria-expanded={action.mark === "link" ? Boolean(linkAnchor) : undefined}
      onpointerdown={(event) => event.preventDefault()}
      onclick={(event) => editor && action.run(editor, event.currentTarget)}
    >
      <Icon data={action.icon} />
    </button>
  {/each}
  {#if hiddenActions.length}
    <button
      class="icon-button"
      type="button"
      title="Другие инструменты"
      aria-label="Другие инструменты"
      aria-haspopup="menu"
      aria-expanded={Boolean(moreAnchor)}
      class:highlight={hiddenActions.some((action) => active.has(action.mark))}
      onpointerdown={(event) => event.preventDefault()}
      onclick={(event) => {
        if (linkAnchor) close(false);
        else moreAnchor = moreAnchor ? undefined : event.currentTarget;
      }}
    >
      <Icon data={MoreHorizontalIcon} />
    </button>
  {/if}
</div>

{#if moreAnchor}
  <EditorMenu anchor={moreAnchor} label="Другие инструменты" align="end" width={238} onClose={closeMore}>
    {#each hiddenActions as action (action.mark)}
      <button
        class="menu-option"
        type="button"
        role="menuitemcheckbox"
        aria-checked={active.has(action.mark)}
        onclick={() => {
          if (!editor || !moreAnchor) return;
          const anchor = moreAnchor;
          closeMore(false);
          action.run(editor, anchor);
        }}
      >
        <Icon data={action.icon} />{action.label}
      </button>
    {/each}
  </EditorMenu>
{/if}
<div class="rich-surface rendered-text" class:empty={!html} bind:this={mount}></div>

{#if linkAnchor}
  <EditorMenu anchor={linkAnchor} label="Ссылка" role="dialog" width={276} initialFocus="input" onClose={close}>
    <form class="link-form" onsubmit={applyLink}>
      <label
        >Адрес ссылки
        <input
          type="text"
          inputmode="url"
          bind:value={linkUrl}
          onkeydown={insertTextTab}
          oninput={() => (linkError = "")}
          placeholder="https://example.com"
        />
      </label>
      {#if showLinkText}
        <label
          >Текст ссылки <input
            type="text"
            bind:value={linkText}
            onkeydown={insertTextTab}
            oninput={() => (linkError = "")}
          /></label
        >
      {/if}
      {#if linkError}<p class="error" role="alert">{linkError}</p>{/if}
      <div class="link-actions">
        <button class="subtle-button" type="submit">Применить</button>
        {#if existingLink}<button class="subtle-button" type="button" onclick={removeLink}>Удалить ссылку</button>{/if}
        <button class="subtle-button" type="button" onclick={() => close(true)}>Отмена</button>
      </div>
    </form>
  </EditorMenu>
{/if}

<style>
  .toolbar {
    grid-area: tools;
    display: flex;
    align-items: center;
    min-width: 0;
    gap: var(--tool-gap);
  }
  .toolbar button {
    flex: 0 0 var(--tool-width);
  }
  .toolbar button[aria-pressed="true"],
  .toolbar button.highlight {
    background: var(--primary-tint);
    color: var(--primary);
  }
  .link-form {
    display: grid;
    gap: 0.4375rem;
    padding: 0.375rem;
  }
  .link-form label {
    display: grid;
    gap: 0.1875rem;
    font-size: 0.8125rem;
  }
  .link-form input {
    width: 100%;
    padding: 0.3125rem 0.4375rem;
    border: 0.0625rem solid var(--border-strong);
    border-radius: var(--radius-small);
  }
  .link-actions {
    display: flex;
    flex-wrap: wrap;
    gap: 0.3125rem;
  }
  .rich-surface {
    grid-column: 1 / -1;
    min-height: 4rem;
    overflow: auto;
    resize: vertical;
    border: 0.0625rem solid var(--border-strong);
    border-radius: var(--radius-small);
    background: var(--code-surface);
  }
  .rich-surface:focus-within {
    border-color: var(--primary);
    background: var(--surface);
  }
  .rich-surface :global(.tiptap) {
    min-height: max(3.875rem, 100%);
    padding: 0.5625rem 0.625rem;
    outline: none;
  }
  .empty :global(.tiptap :is(p, h1, h2, h3):first-child:has(> br.ProseMirror-trailingBreak)::before) {
    float: left;
    height: 0;
    color: var(--muted);
    font: normal 0.9375rem/1.5 var(--font);
    content: "Введите вопрос";
    pointer-events: none;
  }
</style>
