import {
  LeftToRightListBulletIcon,
  LeftToRightListNumberIcon,
  TextBoldIcon,
  TextItalicIcon,
  TextSubscriptIcon,
  TextSuperscriptIcon,
  TextUnderlineIcon
} from "$lib/icons/ui";
import type { Editor } from "@tiptap/core";
import { Subscript } from "@tiptap/extension-subscript";
import { Superscript } from "@tiptap/extension-superscript";
import { StarterKit } from "@tiptap/starter-kit";
import DOMPurify from "dompurify";
import { tabSpaces } from "./text-entry";

interface Tool {
  mark: string;
  label: string;
  icon: typeof TextBoldIcon;
  run: (editor: Editor) => boolean;
}

export const tools: Tool[] = [
  {
    mark: "bold",
    label: "Жирный",
    icon: TextBoldIcon,
    run: (editor) => editor.chain().focus().toggleBold().run()
  },
  {
    mark: "italic",
    label: "Курсив",
    icon: TextItalicIcon,
    run: (editor) => editor.chain().focus().toggleItalic().run()
  },
  {
    mark: "underline",
    label: "Подчёркнутый",
    icon: TextUnderlineIcon,
    run: (editor) => editor.chain().focus().toggleUnderline().run()
  },
  {
    mark: "superscript",
    label: "Надстрочный",
    icon: TextSuperscriptIcon,
    run: (editor) => editor.chain().focus().unsetSubscript().toggleSuperscript().run()
  },
  {
    mark: "subscript",
    label: "Подстрочный",
    icon: TextSubscriptIcon,
    run: (editor) => editor.chain().focus().unsetSuperscript().toggleSubscript().run()
  },
  {
    mark: "bulletList",
    label: "Маркированный список",
    icon: LeftToRightListBulletIcon,
    run: (editor) => editor.chain().focus().toggleBulletList().run()
  },
  {
    mark: "orderedList",
    label: "Нумерованный список",
    icon: LeftToRightListNumberIcon,
    run: (editor) => editor.chain().focus().toggleOrderedList().run()
  }
];

export const headingLevels = [1, 2, 3] as const;
export const safeLinkAttributes = { target: "_blank", rel: "noopener noreferrer" };
const allowedUrl = /^(?:https?:\/\/|mailto:)/i;

export function textExtensions() {
  return [
    StarterKit.configure({
      blockquote: false,
      code: false,
      codeBlock: false,
      heading: { levels: [...headingLevels] },
      horizontalRule: false,
      trailingNode: false,
      link: {
        openOnClick: false,
        defaultProtocol: "https",
        isAllowedUri: (value) => allowedUrl.test(value),
        HTMLAttributes: safeLinkAttributes
      }
    }),
    Subscript,
    Superscript
  ];
}

export function normalizeHtml(raw: string) {
  const clean = DOMPurify.sanitize(raw, {
    ALLOWED_TAGS: ["p", "h1", "h2", "h3", "br", "strong", "em", "u", "sup", "sub", "ul", "ol", "li", "a"],
    ALLOWED_ATTR: ["href", "target", "rel", "start"],
    ALLOW_DATA_ATTR: false,
    ALLOW_ARIA_ATTR: false,
    ALLOWED_URI_REGEXP: allowedUrl,
    RETURN_DOM_FRAGMENT: true
  });
  if (!clean) return "";
  const text = clean.textContent ?? "";
  if (!text.trim() && !text.includes(tabSpaces)) return "";
  for (const link of clean.querySelectorAll("a[href]")) {
    link.setAttribute("target", safeLinkAttributes.target);
    link.setAttribute("rel", safeLinkAttributes.rel);
  }
  const wrapper = document.createElement("div");
  wrapper.append(clean);
  return wrapper.innerHTML;
}

export function linkAddress(value: string) {
  const input = value.trim();
  const hasScheme = /^[a-z][a-z\d+.-]*:/i.test(input);
  const hasHostAndPort = /^(?:localhost\.?|[^\s:/?#]+\.[^\s:/?#]+):\d+(?=[/?#]|$)/i.test(input);
  const loopback = /^(?:localhost\.?|127\.0\.0\.1|\[::1\])(?=[:/?#]|$)/i.test(input);
  const defaultScheme = loopback ? "http" : "https";
  const candidate = hasScheme && !hasHostAndPort ? input : `${defaultScheme}://${input}`;
  if (!allowedUrl.test(candidate)) return;
  try {
    const url = new URL(candidate);
    if (url.protocol === "mailto:" ? url.pathname : url.hostname) return url.href;
  } catch {
    return;
  }
}
