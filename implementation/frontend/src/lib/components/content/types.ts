export const blockLabels = {
  text: "Текст",
  image: "Изображение",
  audio: "Аудио",
  formula: "Формула",
  mermaid: "Диаграмма",
  code: "Код",
  file: "Файл"
} as const;

export const blockTypes = Object.keys(blockLabels) as BlockType[];

export const languageLabels = {
  python: "Python",
  javascript: "JavaScript",
  typescript: "TypeScript",
  java: "Java",
  c: "C",
  cpp: "C++",
  csharp: "C#",
  fsharp: "F#",
  haskell: "Haskell",
  sql: "SQL",
  json: "JSON"
} as const;

export type CodeLanguage = keyof typeof languageLabels;
export const codeLanguages = Object.keys(languageLabels) as CodeLanguage[];
export type BlockType = keyof typeof blockLabels;
export type FileKind = "image" | "audio" | "file";
export type SourceKind = "formula" | "mermaid";

export interface FileReference {
  objectKey: string;
  fileName: string;
  mimeType: string;
  size: number;
}

interface BlockData {
  text: { html: string };
  image: { file: FileReference | null };
  audio: { file: FileReference | null };
  formula: { latex: string };
  mermaid: { source: string };
  code: { code: string; language: CodeLanguage };
  file: { file: FileReference | null };
}

export type ContentItem<T extends BlockType = BlockType> = {
  [K in T]: { id: string; type: K; data: BlockData[K] };
}[T];

export type RenderedSource =
  { status: "pending" } | { status: "ready"; html: string } | { status: "error"; message: string };

export function newBlock(type: BlockType): ContentItem {
  const id = crypto.randomUUID();
  switch (type) {
    case "text":
      return { id, type, data: { html: "" } };
    case "image":
    case "audio":
    case "file":
      return { id, type, data: { file: null } };
    case "formula":
      return { id, type, data: { latex: "" } };
    case "mermaid":
      return { id, type, data: { source: "" } };
    case "code":
      return { id, type, data: { code: "", language: "python" } };
  }
}

export function hasContent(item: ContentItem) {
  switch (item.type) {
    case "text":
      return Boolean(item.data.html.trim());
    case "image":
    case "audio":
    case "file":
      return Boolean(item.data.file);
    case "formula":
      return Boolean(item.data.latex.trim());
    case "mermaid":
      return Boolean(item.data.source.trim());
    case "code":
      return Boolean(item.data.code.trim());
  }
}
