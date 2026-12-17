// Set only in the live session. Results, the editor and teacher projection stay ordinary HTML.
export const protectedContent = Symbol("protected question");

type Content = { text: string } | { html: string };
const textHosts = new WeakMap<HTMLElement, HTMLElement>();

// Rotate only the shell of one text leaf per block. The shadow tree, media, links,
// labels, form controls and their accessible names keep their original nodes.
export function rotateQuestion(node: HTMLElement, enabled: boolean) {
  let timer: number | undefined;
  let fillers: HTMLElement[] = [];
  let generation = 0;
  const shells = new WeakSet<HTMLElement>();
  const initialId = node.id;
  const id = () => "q-" + crypto.randomUUID();

  function rotate() {
    if (document.hidden) return;
    generation++;
    if (!initialId) node.id = id();
    for (const filler of fillers) filler.remove();
    fillers = Array.from({ length: 1 + (generation % 3) }, (_, index) => {
      const filler = document.createElement((generation + index) % 2 ? "i" : "span");
      filler.hidden = true;
      filler.setAttribute("aria-hidden", "true");
      filler.id = id();
      node.append(filler);
      return filler;
    });
    if (document.getSelection()?.isCollapsed === false) return;
    for (const block of node.querySelectorAll<HTMLElement>(".rendered-text, span")) {
      const host = textHosts.get(block);
      if (!host?.isConnected || block.closest("[aria-live]")) continue;
      const previous = host.parentElement;
      const shell = document.createElement(generation % 2 ? "bdi" : "span");
      shell.id = id();
      shell.style.display = "contents";
      shell.style.unicodeBidi = "normal";
      shell.style.direction = "inherit";
      if (previous && shells.has(previous)) previous.replaceWith(shell);
      else host.replaceWith(shell);
      shells.add(shell);
      shell.append(host);
    }
  }

  function stop() {
    window.clearInterval(timer);
    timer = undefined;
    fillers.forEach((filler) => filler.remove());
    fillers = [];
    if (!initialId) node.removeAttribute("id");
    for (const block of node.querySelectorAll<HTMLElement>(".rendered-text, span")) {
      const host = textHosts.get(block);
      const shell = host?.parentElement;
      if (host && shell && shells.has(shell)) shell.replaceWith(host);
    }
  }

  function update(active: boolean) {
    if (!active) {
      if (timer !== undefined) stop();
      return;
    }
    if (timer !== undefined) return;
    rotate();
    timer = window.setInterval(rotate, 500);
  }

  update(enabled);
  return { update, destroy: () => update(false) };
}

// Keep native headings, paragraphs, links and form controls in the light DOM.
// Only leaf text moves into inert hosts, preserving inherited typography and reading order.
// Open roots keep accessible names discoverable. A parser traversing shadow roots can still read them.
export function shield(node: HTMLElement, value: Content) {
  function render(content: Content) {
    textHosts.delete(node);
    if ("text" in content) node.textContent = content.text;
    else node.innerHTML = content.html; // normalized by the same allowlist as the ordinary preview
    if (!HTMLElement.prototype.attachShadow) return;
    const walker = document.createTreeWalker(node, NodeFilter.SHOW_TEXT);
    const leaves: Node[] = [];
    while (walker.nextNode()) if (walker.currentNode.textContent?.trim()) leaves.push(walker.currentNode);
    for (const leaf of leaves) {
      const host = document.createElement("span");
      const root = host.attachShadow({ mode: "open" });
      leaf.parentNode!.replaceChild(host, leaf);
      root.append(leaf);
      if (!textHosts.has(node)) textHosts.set(node, host);
    }
  }
  render(value);
  return { update: render };
}

export function restrictAttempt(page: Document) {
  const events = new AbortController();
  const options = { capture: true, signal: events.signal };
  const cancel = (event: Event) => event.preventDefault();
  for (const name of ["copy", "cut", "paste", "contextmenu"]) page.addEventListener(name, cancel, options);
  page.addEventListener(
    "beforeinput",
    (event) => {
      if (["insertFromPaste", "insertFromPasteAsQuotation", "deleteByCut"].includes(event.inputType)) cancel(event);
    },
    options
  );
  page.addEventListener(
    "keydown",
    (event) => {
      if (event.isComposing || event.getModifierState("AltGraph")) return;
      const { ctrlKey, metaKey, altKey, shiftKey, code } = event;
      const tools = ((ctrlKey && shiftKey) || (metaKey && altKey)) && ["KeyI", "KeyJ", "KeyC", "KeyK"].includes(code);
      const screenshot =
        shiftKey &&
        ((metaKey && ["Digit3", "Digit4", "Digit5"].includes(code)) || ((ctrlKey || metaKey) && code === "KeyS"));
      if (code === "F12" || code === "PrintScreen" || tools || screenshot) cancel(event);
    },
    options
  );
  return () => events.abort();
}
