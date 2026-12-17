import {
  ViewOffIcon,
  ViewIcon,
  BrowserIcon,
  CenterFocusIcon,
  Copy01Icon,
  ScissorIcon,
  ClipboardPasteIcon,
  CursorTextIcon,
  ReloadIcon,
  MouseRightClick01Icon,
  ScissorRectangleIcon,
  SourceCodeIcon
} from "$lib/icons/ui";
import type { ConfirmedEvent, MonitoringEvent } from "./events";
import { duration } from "./format";

export const eventInfo = {
  page_hidden: { label: "Страница скрыта", icon: ViewOffIcon },
  page_visible: { label: "Страница снова видна", icon: ViewIcon },
  window_blurred: { label: "Окно потеряло фокус", icon: BrowserIcon },
  window_focused: { label: "Фокус восстановлен", icon: CenterFocusIcon },
  text_copied: { label: "Копирование", icon: Copy01Icon },
  text_cut: { label: "Вырезание", icon: ScissorIcon },
  text_pasted: { label: "Вставка из буфера", icon: ClipboardPasteIcon },
  text_selected: { label: "Выделение текста", icon: CursorTextIcon },
  page_reloaded: { label: "Перезагрузка страницы", icon: ReloadIcon },
  context_menu_opened: { label: "Вызов контекстного меню", icon: MouseRightClick01Icon },
  screenshot_suspected: { label: "Возможная попытка скриншота", icon: ScissorRectangleIcon },
  devtools_suspected: { label: "Возможное открытие DevTools", icon: SourceCodeIcon }
} satisfies Record<MonitoringEvent["type"], { label: string; icon: typeof ViewOffIcon }>;
export const eventTypes = Object.keys(eventInfo).filter((key): key is keyof typeof eventInfo =>
  Object.hasOwn(eventInfo, key)
);

export function explanation(event: ConfirmedEvent) {
  const area = (region: "test" | "other") => (region === "test" ? "область теста" : "другая часть страницы");
  switch (event.type) {
    case "page_hidden":
      return "Страница теста перестала быть видимой.";
    case "page_visible":
      return "Страница снова видна. Скрытие длилось " + duration(event.payload.durationMs) + ".";
    case "window_blurred":
      return "Фокус ушёл из окна браузера.";
    case "window_focused":
      return "Окно получило фокус через " + duration(event.payload.durationMs) + ".";
    case "page_reloaded":
      return "Браузер сообщил о перезагрузке активной попытки.";
    case "context_menu_opened":
      return "Браузер сообщил о вызове меню · " + area(event.payload.region) + ".";
    case "text_copied":
    case "text_cut":
    case "text_selected":
    case "text_pasted":
      return event.payload.characterCount + " симв. · " + area(event.payload.region) + ".";
    case "screenshot_suspected":
      return "Браузер передал сочетание " + event.payload.shortcut + ".";
    case "devtools_suspected":
      return event.payload.method === "shortcut"
        ? "Нажато сочетание " + event.payload.reason + "."
        : "Изменилась " + (event.payload.reason === "width_gap" ? "ширина" : "высота") + " видимой области окна.";
  }
}

import { PlayIcon, Edit02Icon, ArrowRight02Icon, CheckmarkCircle02Icon, Tick02Icon } from "$lib/icons/ui";
import type { Entry } from "./timeline";

export const actions = {
  Started: { label: "Начало попытки", icon: PlayIcon },
  Navigated: { label: "Переход к вопросу", icon: ArrowRight02Icon },
  Answered: { label: "Ответ сохранён", icon: Tick02Icon },
  Edited: { label: "Ответ изменён", icon: Edit02Icon },
  Submitted: { label: "Работа сдана", icon: CheckmarkCircle02Icon },
  ...eventInfo
} satisfies Record<Entry["kind"], { label: string; icon: string }>;

export const actionTypes = Object.keys(actions).filter((key): key is keyof typeof actions =>
  Object.hasOwn(actions, key)
);
