// Set only in the live session. Results, the editor and teacher projection stay ordinary HTML.
export const protectedContent = Symbol("protected question");

type Content = { text: string } | { html: string };

// Keep native headings, paragraphs, links and form controls in the light DOM.
// Only leaf text moves into inert hosts, preserving inherited typography and reading order.
// Open roots keep accessible names discoverable. A parser traversing shadow roots can still read them.
export function shield(node: HTMLElement, value: Content) {
  function render(content: Content) {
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
