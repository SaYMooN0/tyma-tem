import { cpp } from "@codemirror/lang-cpp";
import { java } from "@codemirror/lang-java";
import { javascript } from "@codemirror/lang-javascript";
import { json } from "@codemirror/lang-json";
import { python } from "@codemirror/lang-python";
import { sql, SQLite } from "@codemirror/lang-sql";
import { HighlightStyle, StreamLanguage, syntaxHighlighting } from "@codemirror/language";
import { c, csharp } from "@codemirror/legacy-modes/mode/clike";
import { fSharp } from "@codemirror/legacy-modes/mode/mllike";
import { haskell } from "@codemirror/legacy-modes/mode/haskell";
import type { Extension } from "@codemirror/state";
import { EditorView } from "@codemirror/view";
import { tags } from "@lezer/highlight";
import cIcon from "./icon-language-c.svg?url";
import cppIcon from "./icon-language-cpp.svg?url";
import csharpIcon from "./icon-language-csharp.svg?url";
import javaIcon from "./icon-language-java.svg?url";
import javascriptIcon from "./icon-language-javascript.svg?url";
import jsonIcon from "./icon-language-json.svg?url";
import fsharpIcon from "./icon-language-fsharp.svg?url";
import haskellIcon from "./icon-language-haskell.svg?url";
import pythonIcon from "./icon-language-python.svg?url";
import sqlIcon from "./icon-language-sql.svg?url";
import typescriptIcon from "./icon-language-typescript.svg?url";
import type { CodeLanguage } from "./types";

export const languageIcons: Record<CodeLanguage, string> = {
  python: pythonIcon,
  javascript: javascriptIcon,
  typescript: typescriptIcon,
  java: javaIcon,
  c: cIcon,
  cpp: cppIcon,
  csharp: csharpIcon,
  fsharp: fsharpIcon,
  haskell: haskellIcon,
  sql: sqlIcon,
  json: jsonIcon
};

const languages: Record<CodeLanguage, Extension> = {
  python: python(),
  javascript: javascript(),
  typescript: javascript({ typescript: true }),
  java: java(),
  c: StreamLanguage.define(c),
  cpp: cpp(),
  csharp: StreamLanguage.define(csharp),
  fsharp: StreamLanguage.define(fSharp),
  haskell: StreamLanguage.define(haskell),
  sql: sql({ dialect: SQLite }),
  json: json()
};

export const languageExtension = (language: CodeLanguage) => languages[language];

export const codeAppearance = [
  syntaxHighlighting(
    HighlightStyle.define([
      { tag: [tags.keyword, tags.modifier, tags.definitionKeyword], color: "#7436a4" },
      { tag: [tags.string, tags.regexp], color: "#187151" },
      { tag: [tags.number, tags.bool, tags.null], color: "#a44b17" },
      { tag: tags.comment, color: "#63738a", fontStyle: "italic" },
      { tag: [tags.typeName, tags.className, tags.propertyName], color: "#2855a0" },
      { tag: tags.function(tags.variableName), color: "#2855a0" }
    ])
  ),
  EditorView.theme({
    "&": { backgroundColor: "var(--code-surface)", color: "var(--text)", minWidth: "0" },
    "&.cm-focused": { outline: "none" },
    ".cm-content": { fontFamily: "var(--mono)", padding: "6px 0" },
    ".cm-scroller": { overflow: "auto", maxHeight: "360px" },
    ".cm-line": { padding: "0 8px" },
    ".cm-gutters": {
      backgroundColor: "var(--code-surface)",
      color: "var(--muted)",
      borderRight: "1px solid var(--border)"
    }
  })
];
