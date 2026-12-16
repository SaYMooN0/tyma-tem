import type { Draft } from "$lib/ts/backend/tests-creation";

export type Issue = { path: string; message: string; question?: number };
export type Block = {
  title: string;
  tab: "questions" | "structure" | "main";
  path: string;
  position?: number;
  question?: number;
  messages: string[];
};

function section(path: string) {
  if (path.startsWith("questions") || path === "content") return "questions";
  return path.startsWith("structure") ? "structure" : "main";
}

const sections = { questions: "Вопросы", structure: "Структура", main: "Главное" };

export function groupIssues(issues: Issue[]) {
  const groups = new Map<string, Block>();
  for (const { path, message, question } of issues) {
    const slot = path.match(/^structure[.\[]+(\d+)/)?.[1];
    const position = slot === undefined ? undefined : Number(slot);
    const tab = section(path);
    let title = sections[tab];
    if (question !== undefined) title = "Вопрос " + (question + 1);
    if (position !== undefined) title = "Структура · Позиция " + (position + 1);
    const group = groups.get(title);
    if (group) group.messages.push(message);
    else groups.set(title, { title, tab, question, position, path, messages: [message] });
  }
  return [...groups.values()];
}

const forms = new Intl.PluralRules("ru");

export function issueCount(count: number) {
  const form = forms.select(count);
  return count + (form === "one" ? " ошибку" : form === "few" ? " ошибки" : " ошибок");
}

export function issuesFor(fields?: Record<string, string[]>): Issue[] {
  return Object.entries(fields ?? {}).flatMap(([path, messages]) => {
    const index = path.match(/questions[.\[]+(\d+)/i)?.[1];
    return messages.map((message) => ({ message, path, question: index === undefined ? undefined : Number(index) }));
  });
}

export type Confirmation =
  | { stateName: "ready"; error?: string }
  | { stateName: "waiting"; publicationId?: string; error?: string }
  | { stateName: "stale" }
  | { stateName: "published"; version: string };

export function confirmation(
  revision: number,
  publicationId: string | undefined,
  updated: Pick<Draft, "revision" | "publication">
): Confirmation {
  const result = updated.publication;
  if (updated.revision !== revision) return { stateName: "stale" };
  if (result?.draftRevision !== revision) {
    return publicationId
      ? { stateName: "waiting", publicationId }
      : { stateName: "ready", error: "Заявка на публикацию не найдена. Повторите публикацию." };
  }
  if (publicationId && result.publicationId !== publicationId) return { stateName: "stale" };
  return result.publishedVersion
    ? { stateName: "published", version: result.publishedVersion }
    : { stateName: "waiting", publicationId: result.publicationId };
}

export function corrections(issues: Issue[]) {
  const groups = new Map<string, { heading: string; message: string; issues: Issue[] }>();
  for (const issue of issues) {
    const heading = sections[section(issue.path)];
    const message = instruction(issue);
    const key = heading + "/" + message;
    const group = groups.get(key);
    if (group) group.issues.push(issue);
    else groups.set(key, { heading, message, issues: [issue] });
  }
  return [...groups.values()]
    .map(({ heading, message, issues }) => ({ heading, message, targets: groupIssues(issues) }))
    .sort((a, b) => b.targets.length - a.targets.length);
}

function instruction({ path, message }: Issue) {
  const field = path.split(".").at(-1);
  if (field === "expectedAnswer") return "Укажите правильный ответ";
  if (field === "content" && path !== "content") return "Заполните текст вопроса (до 8 000 символов)";
  if (field === "contentItems") return "Добавьте содержимое вопроса (до 100 блоков)";
  if (field === "questionIds") return "Укажите, какие вопросы попадут в вариант";
  if (field === "choices" && message.includes("60")) return "Заполните варианты ответа (от 2 до 60)";
  if (field === "maxPoints") return "Укажите балл больше нуля и не больше 10 000";
  if (field === "pattern") return "Исправьте регулярное выражение для проверки ответа";
  const block = path.match(/contentItems\[(\d+)\]/);
  if (block) return "Блок " + (Number(block[1]) + 1) + " · " + message;
  return message;
}
