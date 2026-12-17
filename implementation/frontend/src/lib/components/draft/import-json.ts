import {
  codeLanguages,
  type CodeLanguage,
  type ContentItem,
  type FileKind,
  type FileReference
} from "../content/types.ts";
import { kinds, type Choice, type Question, type TestContent } from "../../ts/backend/questions.ts";

export const examples = [
  {
    kind: "SingleChoice",
    blocks: ["Что выведет код?", { code: "print(2 + 3)", language: "python" }],
    choices: ["4", "5"],
    answer: 2
  },
  {
    kind: "MultipleChoice",
    blocks: ["Какие числа чётные?"],
    choices: ["2", "3", "4"],
    answer: [1, 3],
    mode: "Proportional"
  },
  {
    kind: "Matching",
    blocks: ["Соотнесите названия и формулы."],
    items: ["Вода", "Кислород"],
    choices: [{ formula: "O_2" }, { formula: "H_2O" }],
    answer: [2, 1]
  },
  {
    kind: "Classification",
    blocks: ["Разделите файлы по типу."],
    items: ["report.pdf", "voice.wav", "song.mp3"],
    categories: ["Документы", "Звук"],
    answer: [1, 2, 2]
  },
  { kind: "Ordering", blocks: ["Расположите по возрастанию."], choices: ["10", "2", "4"], answer: [2, 3, 1] },
  { kind: "FreeInput", blocks: ["Решите уравнение.", { formula: "x+3=5" }], pattern: "^2$" },
  {
    kind: "FreeInput",
    blocks: ["Поясните ход решения.", { mermaid: "graph LR\nA[Условие] --> B[Вывод]" }],
    points: 3,
    mode: "Manual"
  }
];
export const attachmentExamples = [
  {
    kind: "SingleChoice",
    blocks: ["Какая схема описана в записи?", { audio: "voice.wav" }, { file: "plan.pdf" }],
    choices: [{ image: "a.png" }, { image: "b.png" }],
    answer: 1
  },
  {
    kind: "MultipleChoice",
    blocks: ["Какие выражения дают число на рисунке?", { image: "five.png" }],
    choices: [{ code: "2+3", language: "python" }, { formula: "2^2" }, { mermaid: "graph LR\nA[5]" }],
    answer: [1, 3]
  }
];
export const prompt = [
  "Составь задание для платформы тестирования. Верни только валидный JSON без Markdown и пояснений вне объекта. Если я указал тему, категорию, тип или число вопросов, следуй им. Остальное выбери сам. По умолчанию составь один вопрос. Проверь ответы.",
  'Единственная форма ответа — {"questions":[...]} из 1–100 вопросов. У каждого kind и blocks (от 1 до 100 блоков). Необязательны category (категория вопроса, строка до 100 символов), points (баллы, по умолчанию 1, больше 0 и до 10000 включительно), explanation (объяснение), shuffle (только для вопросов с вариантами, true для перемешивания. У FreeInput это поле пропусти). Не присылай UUID, HTML, URL, base64 и другие поля.',
  "Блок условия — обычная строка или объект с одним из ключей formula (LaTeX без долларов), mermaid (исходный текст), code (также укажи language из списка " +
    codeLanguages.join(", ") +
    "), image, audio, file. Для последних трёх укажи точное имя файла с расширением. Используй вложения только если я их назвал. Я прикреплю сами файлы при импорте. Элементы choices, categories, items допускают те же блоки, кроме audio и file. В каждом списке от 2 до 60 элементов.",
  "Нумерация с 1. SingleChoice — номер. MultipleChoice — непустой массив разных номеров. Ordering — перестановка всех номеров в правильном порядке. Matching и Classification — для каждого items по порядку укажи номер choices или categories. В Matching используй каждый вариант ровно раз. Для этих типов mode — Exact либо FullOrZero. У MultipleChoice допустим также Proportional. FreeInput — без answer, mode Manual для ручной проверки или pattern (регулярное выражение .NET до 500 символов) для автоматической. Экранируй обратные слеши в JSON.",
  "Пример без вложений",
  JSON.stringify({ questions: examples }),
  "Пример с вложениями",
  JSON.stringify({ questions: attachmentExamples }),
  "Мой вопрос или тема",
  ""
].join("\n");

type ObjectValue = Record<string, unknown>;
function object(v: unknown, allowed: string[]): ObjectValue {
  if (!v || typeof v !== "object" || Array.isArray(v)) throw Error("Ожидается объект JSON.");
  const extra = Object.keys(v).find((key) => !allowed.includes(key));
  if (extra !== undefined) throw Error("Неизвестное поле «" + extra + "».");
  return v as ObjectValue;
}
function list(v: unknown, min: number, max: number, name: string): unknown[] {
  if (!Array.isArray(v) || v.length < min || v.length > max)
    throw Error(name + " — от " + min + " до " + max + " элементов.");
  return v;
}
function text(v: unknown, limit = 128000): string {
  if (typeof v !== "string" || !v.trim() || v.includes("\0") || v.length > limit)
    throw Error("Нужен непустой текст до " + limit + " символов.");
  return v;
}
export function parseImport(source: string, available: number) {
  if (new TextEncoder().encode(source).length > 2 * 1024 * 1024) throw Error("JSON больше 2 МиБ.");
  let value: unknown;
  try {
    value = JSON.parse(source.trim());
  } catch {
    throw Error("Проверьте синтаксис JSON. Вставьте объект без разметки Markdown.");
  }
  if (available < 1) throw Error("В тесте нет места для новых вопросов.");
  const entries = list(object(value, ["questions"]).questions, 1, available, "questions");
  const attachments = new Map<string, { kind: FileKind; targets: { file: FileReference | null }[] }>();
  function block(raw: unknown, option = false): ContentItem {
    const id = crypto.randomUUID();
    if (typeof raw === "string") {
      const escaped = text(raw, option ? 800 : 128000)
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replace(/\r?\n/g, "<br>");
      return { id, type: "text", data: { html: "<p>" + escaped + "</p>" } };
    }
    const b = object(raw, ["formula", "mermaid", "code", "language", "audio", "image", "file"]);
    const keys = Object.keys(b).filter((k) => k !== "language");
    if (keys.length !== 1 || ("language" in b && !("code" in b))) throw Error("Укажите один тип блока.");
    const type = keys[0],
      data = text(b[type]);
    if (type === "formula") return { id, type, data: { latex: data } };
    if (type === "mermaid") return { id, type, data: { source: data } };
    if (type === "code") {
      const language = b.language as CodeLanguage;
      if (!codeLanguages.includes(language)) throw Error("Укажите язык кода из списка.");
      return { id, type, data: { code: data, language } };
    }
    if ((type !== "image" && type !== "audio" && type !== "file") || (option && type !== "image"))
      throw Error("В варианте ответа нельзя использовать аудио и файлы.");
    if (data.length > 255 || /[\\/:\p{Cc}]/u.test(data)) throw Error("Для вложения укажите только имя файла.");
    const ref = { file: null };
    const file = attachments.get(data) ?? { kind: type, targets: [] };
    if (file.kind !== type) throw Error("У файла «" + data + "» разные типы.");
    file.targets.push(ref);
    attachments.set(data, file);
    return { id, type, data: ref };
  }
  function options(values: unknown, label: string): Choice[] {
    return list(values, 2, 60, label).map((value) => {
      const b = block(value, true);
      const summary =
        typeof value === "string"
          ? value
          : "file" in b.data
            ? String((value as ObjectValue).image)
            : Object.values(b.data)[0];
      return {
        id: crypto.randomUUID(),
        text: String(summary).slice(0, 800),
        ...(typeof value === "string" ? {} : { block: b })
      };
    });
  }
  function question(raw: unknown): Question {
    const kind = (raw as ObjectValue | null)?.kind as Question["kind"];
    if (!kinds.includes(kind)) throw Error("Укажите допустимый тип kind.");
    const groups = kind === "Matching" || kind === "Classification";
    const input = kind === "FreeInput";
    const q = object(raw, [
      "kind",
      "blocks",
      "points",
      "category",
      "explanation",
      "mode",
      ...(input
        ? ["pattern"]
        : ["answer", "shuffle", kind === "Classification" ? "categories" : "choices", ...(groups ? ["items"] : [])])
    ]);
    const blocks = list(q.blocks, 1, 100, "blocks");
    const points = q.points === undefined ? 1 : q.points;
    if (typeof points !== "number" || !(points > 0 && points <= 10000))
      throw Error("Баллы должны быть больше 0 и не больше 10 000.");
    if (q.shuffle !== undefined && typeof q.shuffle !== "boolean") throw Error("shuffle должен быть true или false.");
    const result: Question = {
      questionId: crypto.randomUUID(),
      kind,
      maxPoints: points,
      category: q.category === undefined ? undefined : text(q.category, 100).trim(),
      contentItems: blocks.map((v) => block(v)),
      content: blocks
        .map((v) => (typeof v === "string" ? v : Object.values(v as ObjectValue)[0]))
        .join(" ")
        .slice(0, 500),
      explanation: q.explanation === undefined ? undefined : text(q.explanation, 8000),
      answerOrder: q.shuffle ? "Random" : "Preserve"
    };
    if (input) {
      const regex = q.pattern !== undefined;
      if (q.mode !== undefined && q.mode !== (regex ? "Regex" : "Manual"))
        throw Error("Для автоматической проверки нужен pattern, для ручной — только Manual.");
      result.gradingRule = regex ? { mode: "Regex", pattern: text(q.pattern, 500) } : { mode: "Manual" };
      return result;
    }
    const mode = q.mode === undefined ? "Exact" : q.mode;
    if (mode !== "Exact" && mode !== "FullOrZero" && !(kind === "MultipleChoice" && mode === "Proportional"))
      throw Error("Правило проверки не подходит типу вопроса.");
    result.gradingRule = { mode };
    const key = kind === "Classification" ? "categories" : "choices";
    const values = options(q[key], key);
    result[key] = values;
    function id(n: unknown) {
      if (typeof n !== "number" || !Number.isInteger(n) || !values[n - 1])
        throw Error("В answer нужен номер от 1 до " + values.length + ".");
      return values[n - 1].id;
    }
    if (kind === "SingleChoice") result.expectedAnswer = id(q.answer);
    else {
      const items = groups ? options(q.items, "items") : undefined;
      if (items) result.items = items;
      if (kind === "Matching" && items?.length !== values.length)
        throw Error("Списки для сопоставления должны быть равны.");
      const size = items?.length ?? values.length;
      const ids = list(q.answer, kind === "MultipleChoice" ? 1 : size, size, "answer").map(id);
      if (kind !== "Classification" && new Set(ids).size !== ids.length) throw Error("В answer повторяется номер.");
      result.expectedAnswer = items ? Object.fromEntries(items.map((item, i) => [item.id, ids[i]])) : ids;
    }
    return result;
  }
  const questions = entries.map((v, i) => {
    try {
      return question(v);
    } catch (e) {
      throw Error("Вопрос " + (i + 1) + ". " + (e as Error).message);
    }
  });
  return { questions, attachments };
}

export function appendImport(content: TestContent, questions: Question[]): TestContent {
  return {
    ...content,
    questions: [...content.questions, ...questions],
    structure: [
      ...content.structure,
      ...questions.map((q) => ({
        slotId: crypto.randomUUID(),
        kind: "Fixed" as const,
        questionIds: [q.questionId]
      }))
    ]
  };
}
