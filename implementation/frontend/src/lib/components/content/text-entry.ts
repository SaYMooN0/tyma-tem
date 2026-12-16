export const tabSpaces = "    ";

export function isTextTab(event: KeyboardEvent) {
  return (
    event.key === "Tab" && !event.isComposing && !event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey
  );
}

export function insertTextTab(event: KeyboardEvent & { currentTarget: HTMLInputElement | HTMLTextAreaElement }) {
  if (!isTextTab(event)) return;
  event.preventDefault();
  const field = event.currentTarget;
  // Use the browser's editing command so the insertion can be undone.
  if (document.execCommand("insertText", false, tabSpaces)) return;
  field.setRangeText(tabSpaces, field.selectionStart ?? 0, field.selectionEnd ?? 0, "end");
  field.dispatchEvent(new Event("input", { bubbles: true }));
}
