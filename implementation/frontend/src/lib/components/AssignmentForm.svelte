<script lang="ts">
  import { page } from "$app/state";
  import { recovery } from "$lib/ts/recovery";
  import { onMount, tick, untrack } from "svelte";
  import { goto, beforeNavigate } from "$app/navigation";
  import { toast } from "svelte-sonner";
  import { ApiSessionsService as sessions, type Session, type Assignment } from "$lib/ts/backend/sessions";
  import type { TestCard } from "$lib/ts/backend/tests-storage";
  import { failureText } from "$lib/ts/backend-result";
  import { modes } from "$lib/ts/schedule";
  import { backTo, logout } from "$lib/ts/navigation";
  import Participants from "./assignment/Participants.svelte";
  import TestPicker from "./assignment/TestPicker.svelte";
  import Period from "./assignment/Period.svelte";
  import SettingHint from "./SettingHint.svelte";
  import ConfirmAction from "./ConfirmAction.svelte";
  import Segmented from "./Segmented.svelte";
  import Switch from "./Switch.svelte";
  import { boundary, schedule, checkPeriod, versionTime, sessionName } from "./assignment/period";

  let {
    existing,
    token,
    tests = [],
    initialId = ""
  }: { existing?: Session; token: string; tests?: TestCard[]; initialId?: string } = $props();
  const initial = untrack(() => existing);
  let closed = $state(!!initial && initial.status !== "Open");
  const link = $derived(
    initial
      ? "/sessions/" + initial.sessionId + "?from=" + encodeURIComponent(backTo("/sessions"))
      : backTo("/sessions", "/tests", "/catalog")
  );
  let testId = $state(untrack(() => initial?.testId ?? initialId));
  const selected = $derived(tests.find((test) => test.testId === testId));
  let groupIds = $state<string[]>([...(initial?.groupIds ?? [])]);
  let studentIds = $state<string[]>([...(initial?.studentIds ?? [])]);
  let total = $state(0);
  let individualCount = $state(initial?.studentIds.length ?? 0);
  let start = $state(boundary(initial?.startsAt)),
    end = $state(boundary(initial?.endsAt));
  let unlimited = $state(!!initial && initial.maxAttempts == null);
  let attempts = $state(String(initial?.maxAttempts ?? 2));
  let monitoringEnabled = $state(initial?.monitoringEnabled ?? true);
  let blockSuspiciousActions = $state(initial?.blockSuspiciousActions ?? false);
  let obfuscationEnabled = $state(initial?.obfuscationEnabled ?? false);
  let locked = $state(initial?.optionsLocked ?? false);
  const auto = $derived(sessionName(selected?.name ?? "", start, end, groupIds.length, individualCount));
  let custom = $state<string | undefined>(initial?.name);
  // При редактировании старых назначений точное число отдельных студентов известно после загрузки групп.
  let resolved = !initial;
  $effect(() => {
    if (!resolved && total > 0) {
      resolved = true;
      if (initial && custom === initial.name && custom === auto) custom = undefined;
    }
  });
  const name = $derived(custom ?? auto);
  let saving = $state(false),
    saved = $state(false),
    tried = $state(false);
  let message = $state("");
  let form: HTMLFormElement;
  const snapshot = $derived(
    JSON.stringify([
      name.trim(),
      testId,
      [...groupIds].sort(),
      [...studentIds].sort(),
      start.mode === "Manual" ? null : start,
      end.mode === "Manual" ? null : end,
      unlimited ? null : attempts,
      monitoringEnabled,
      obfuscationEnabled,
      blockSuspiciousActions
    ])
  );
  const baseline = untrack(() => snapshot);
  const changed = $derived(snapshot !== baseline);
  const fields = $derived({
    testId,
    custom,
    groupIds,
    studentIds,
    start,
    end,
    unlimited,
    attempts,
    monitoringEnabled,
    obfuscationEnabled,
    blockSuspiciousActions
  });
  const backup = untrack(() =>
    recovery<{ revision?: number; value: typeof fields }>(
      page.data.account?.user.userId,
      "assignment." + (initial?.sessionId ?? "new." + initialId)
    )
  );
  let storageError = $state(false);
  let recovered = $state(false);
  const local = untrack(() => backup.read());
  let stale = $state(!!local && !untrack(() => closed) && initial?.revision !== local.revision);
  function restore() {
    if (!local?.value || closed) return;
    const value = local.value;
    if (!Array.isArray(value.groupIds) || !Array.isArray(value.studentIds) || !value.start || !value.end) return;
    if (!initial) testId = value.testId;
    ({ custom, groupIds, studentIds, end } = value);
    if (!locked)
      ({ start, unlimited, attempts, monitoringEnabled, obfuscationEnabled, blockSuspiciousActions } = value);
    recovered = true;
    stale = false;
  }
  untrack(() => {
    if (!stale) restore();
  });
  $effect(() => {
    if (stale) return;
    storageError = !backup.write(
      !saved && changed && !closed ? { revision: initial?.revision, value: fields } : undefined
    );
  });
  $effect(() => {
    // Сбросить прошлую ошибку и при смене настроек кнопками или переключателями.
    void snapshot;
    void total;
    message = "";
  });
  const periodError = $derived(checkPeriod(start, end, new Date()));
  const attemptsValid = $derived(
    unlimited || (/^\d+$/.test(attempts) && Number(attempts) >= 1 && Number(attempts) <= 10000)
  );
  const invalidName = $derived(!name.trim() || name.trim().length > 200);
  const noParticipants = $derived(!groupIds.length && !studentIds.length);
  const description = $derived(
    closed
      ? "Изменять можно только открытые сессии."
      : locked
        ? "Сессия уже началась. Можно изменить название, участников и время завершения."
        : ""
  );
  async function refreshOptions() {
    if (!initial || closed) return;
    const current = await sessions.read(fetch, token, initial.sessionId);
    if (!current.isOk) return;
    closed = current.status !== "Open";
    if (!closed && current.optionsLocked && !locked) {
      locked = true;
      start = boundary(current.startsAt);
      unlimited = current.maxAttempts == null;
      attempts = String(current.maxAttempts ?? 2);
      monitoringEnabled = current.monitoringEnabled;
      obfuscationEnabled = current.obfuscationEnabled;
      blockSuspiciousActions = current.blockSuspiciousActions;
      toast.info("Сессия началась. Для заблокированных настроек показаны действующие значения.");
    }
  }
  onMount(() => {
    if (!initial || closed) return;
    const timer = window.setInterval(() => {
      if (!locked && initial.startsAt && Date.parse(initial.startsAt) <= Date.now()) void refreshOptions();
      else if (initial.endsAt && Date.parse(initial.endsAt) <= Date.now()) void refreshOptions();
    }, 5000);
    return () => window.clearInterval(timer);
  });
  let leave: ConfirmAction;
  let leaving = false;
  beforeNavigate((nav) => {
    if (nav.willUnload || !nav.to) return;
    if (saved || leaving || (!changed && !saving)) return;
    nav.cancel();
    if (saving) return;
    const url = nav.to.url;
    void leave
      .ask({
        title: "Выйти без сохранения?",
        message: initial
          ? "Изменения назначения будут потеряны."
          : "Назначение не будет создано. Выбранные настройки и состав не сохранятся.",
        accept: "Выйти без сохранения",
        danger: true
      })
      .then(async (ok) => {
        if (!ok) return;
        backup.write(undefined);
        leaving = true;
        if (nav.type === "popstate") history.go(nav.delta);
        else {
          try {
            if (url.pathname === "/login") await logout();
            else await goto(url);
          } finally {
            leaving = false;
          }
        }
      });
  });
  const attemptOptions = [
    { value: "limited", label: "Ограничить" },
    { value: "unlimited", label: "Без лимита" }
  ] as const;
  async function invalid(reason: string, selector: string) {
    message = reason;
    await tick();
    form.querySelector<HTMLElement>(selector)?.focus();
  }
  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (saving || closed || stale) return;
    tried = true;
    message = "";
    if (!selected) return invalid("Выберите опубликованный тест.", "#test-search");
    if (invalidName) return invalid("Укажите название от 1 до 200 символов.", "#session-name");
    const timing = checkPeriod(start, end, new Date());
    if (timing) {
      const field = timing.field === "start" ? "Начало" : "Завершение";
      return invalid(timing.message, '[aria-label="' + field + ", " + timing.part + '"]');
    }
    if (!attemptsValid) return invalid("Укажите от 1 до 10 000 попыток или снимите ограничение.", "#attempts");
    if (noParticipants || !total)
      return invalid(
        noParticipants
          ? "Добавьте группу или хотя бы одного студента."
          : "Состав ещё не подтверждён. Проверьте выбранных участников.",
        "#group-search"
      );
    const common = { name: name.trim(), groupIds, studentIds, end: schedule(end, initial?.endsAt) };
    const input: Assignment = {
      ...common,
      start: schedule(start, initial?.startsAt),
      maxAttempts: unlimited ? null : Number(attempts),
      monitoringEnabled,
      obfuscationEnabled,
      blockSuspiciousActions
    };
    saving = true;
    try {
      const result = initial
        ? await sessions.update(fetch, token, initial.sessionId, locked ? common : input)
        : await sessions.create(fetch, token, { ...input, testId });
      if (!result.isOk) {
        if (result.errKey === "SessionOptionsLocked") {
          await refreshOptions();
          if (!locked) message = failureText(result);
        } else
          message =
            ("fields" in result && result.fields && Object.values(result.fields).flat()[0]) || failureText(result);
        return;
      }
      saved = true;
      backup.write(undefined);
      toast.success(initial ? "Назначение сохранено" : "Тест назначен");
      await goto(
        "/sessions/" + result.sessionId + "?from=" + encodeURIComponent(backTo("/sessions", "/tests", "/catalog")),
        { refreshAll: true, replace: true }
      );
    } finally {
      saving = false;
    }
  }
</script>

<svelte:window onfocus={refreshOptions} />
<svelte:head><title>{initial ? "Изменить назначение" : "Назначить тест"} · tthack</title></svelte:head>
<form bind:this={form} onsubmit={submit} novalidate>
  <h1>{initial ? "Изменить назначение" : "Назначение теста"}</h1>
  {#if stale}
    <div class="notice line" role="status">
      Сессия изменилась после последней правки на этом устройстве.
      <button type="button" onclick={restore}>Восстановить черновик</button>
      <button type="button" onclick={() => (stale = false)}>Оставить данные сервера</button>
    </div>
  {:else if storageError && changed}
    <p class="field-error" role="alert">Черновик недоступен. Сохраните изменения до выхода.</p>
  {:else if recovered && changed}
    <p class="notice" role="status">Восстановлены настройки с этого устройства. Проверьте их перед сохранением.</p>
  {/if}
  {#if description}<p class="notice">{description}</p>{/if}
  <fieldset class="identity" disabled={saving || closed || stale} aria-label="Тест и название сессии">
    <div>
      {#if initial}
        <div class="fixed"><span>Тест</span><strong>{selected?.name ?? initial.testName}</strong></div>
      {:else}
        <TestPicker {tests} bind:value={testId} error={tried && !selected ? "Выберите тест" : undefined} />
      {/if}
    </div>
    <div class="title">
      <div class="spread">
        <label for="session-name">Название сессии</label>
        {#if custom !== undefined}
          <button type="button" class="reset" onclick={() => (custom = undefined)}>Составить автоматически</button>
        {:else}<small>Заполняется автоматически</small>{/if}
      </div>
      <input
        id="session-name"
        value={name}
        maxlength="200"
        required
        aria-invalid={tried && invalidName}
        placeholder="Выберите тест или введите название"
        oninput={(e) => (custom = e.currentTarget.value)}
      />
    </div>
    {#if selected}
      <ul class="facts">
        <li>{modes[selected.navigation]}</li>
        <li>Вопросов в варианте — {selected.variantQuestionCount}</li>
        <li>{selected.questionOrder === "Random" ? "Случайный порядок" : "Заданный порядок"}</li>
        <li>{selected.allowAnswerEditing ? "Ответы можно менять" : "Ответы нельзя менять"}</li>
        <li>Версия от {versionTime(selected.publishedAt)}</li>
      </ul>
    {/if}
  </fieldset>
  <div class="columns">
    <fieldset class="settings" disabled={saving || closed || stale} aria-label="Настройки сессии">
      <Period bind:start bind:end {locked} error={tried && periodError ? periodError.message : undefined} />
      <section>
        <h2>Условия прохождения</h2>
        <div class="limit">
          <span>Попытки</span>
          <div class="options">
            <Segmented
              divided
              label="Попытки"
              options={attemptOptions}
              disabled={locked}
              bind:value={() => (unlimited ? "unlimited" : "limited"), (mode) => (unlimited = mode === "unlimited")}
            />
          </div>
          {#if !unlimited}
            <div class="amount">
              <input
                id="attempts"
                type="text"
                inputmode="numeric"
                maxlength="5"
                disabled={locked}
                aria-invalid={!attemptsValid}
                aria-describedby={attemptsValid ? undefined : "attempt-error"}
                value={attempts}
                onfocus={(e) => e.currentTarget.select()}
                oninput={(e) => {
                  attempts = e.currentTarget.value.replace(/\D/g, "");
                  e.currentTarget.value = attempts;
                }}
              />
              <label for="attempts">на студента</label>
            </div>
          {:else}<small>Любое число попыток</small>{/if}
          {#if !attemptsValid}<small class="field-error" id="attempt-error">Укажите от 1 до 10 000 попыток.</small>{/if}
          {#if selected?.navigation === "SharedAndControlled"}<small class="managed"
              >Один запуск преподавателя даёт одну попытку.</small
            >{/if}
        </div>
        <div class="protection">
          <div>
            <Switch stable label="Мониторинг" bind:checked={monitoringEnabled} disabled={locked} />
            <SettingHint
              label="Как работает мониторинг"
              text="Записывает действия во время попытки, включая переключение вкладок и вставку текста. События доступны в журнале."
            />
          </div>
          <div>
            <Switch
              stable
              label="Запретить подозрительные действия"
              bind:checked={blockSuspiciousActions}
              disabled={locked}
            />
            <SettingHint
              label="Какие действия запрещены"
              text="Во время попытки на всей странице блокируются копирование, вырезание, вставка, контекстное меню и доступные странице сочетания клавиш для вызова DevTools и создания скриншотов. Браузер и ОС могут перехватить клавиши раньше. Запретить системные снимки экрана, съёмку камерой и открытие DevTools через меню браузера сайт не может."
            />
          </div>
          <div>
            <Switch stable label="Обфускация" bind:checked={obfuscationEnabled} disabled={locked} />
            <SettingHint
              label="Как работает обфускация"
              text="Кодирует текст вопросов и вариантов при передаче студенту. На экране текст остаётся обычным."
            />
          </div>
        </div>
      </section>
    </fieldset>
    <div class="people">
      <Participants
        {token}
        bind:groupIds
        bind:studentIds
        bind:total
        bind:individualCount
        disabled={saving || closed || stale}
      />
    </div>
  </div>
  <footer>
    {#if message}<p role="alert" class="field-error">{message}</p>
    {:else}<span class="summary"
        >{total ? "Участников — " + total : "Участники не выбраны"} · {start.mode === "Manual"
          ? "Запуск вручную"
          : "Начало " + start.date + " в " + start.time}</span
      >{/if}
    <div class="line">
      <a class="button" href={link}>{closed ? "К сессии" : "Отмена"}</a>
      {#if !closed}
        <button
          class="primary"
          type="submit"
          disabled={saving || stale || !tests.length || (initial && !changed)}
          aria-busy={saving}>{saving ? "Сохраняем…" : initial ? "Сохранить изменения" : "Назначить тест"}</button
        >
      {/if}
    </div>
  </footer>
</form>
<ConfirmAction bind:this={leave} />

<style>
  form {
    --column-gap: clamp(2rem, 4vw, 5rem);
    display: flex;
    flex-direction: column;
    gap: 1.5rem;
    scroll-padding-bottom: 6rem;
    min-height: calc(100dvh - var(--page-padding));
    margin-bottom: calc(-1 * var(--page-padding));
    padding: 0;
  }
  fieldset {
    padding: 0;
    margin: 0;
    min-width: 0;
    border: 0;
  }
  .identity,
  .columns {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    align-items: start;
    gap: 0.875rem var(--column-gap);
  }
  .identity {
    padding-bottom: 1.5rem;
    border-bottom: 1px solid var(--border);
  }
  .fixed,
  .title {
    display: grid;
    gap: 0.5rem;
    font-size: 0.875rem;
  }
  .fixed strong {
    min-height: 2.625rem;
    padding: 0.625rem 0.875rem;
    border-radius: var(--radius);
    background: var(--editor-surface);
    overflow-wrap: anywhere;
  }
  .title .spread,
  .fixed span {
    display: flex;
    align-items: center;
    min-height: 1.5rem;
  }
  .reset {
    padding: 0;
    min-height: 1.5rem;
    border: 0;
    font-size: 0.875rem;
  }
  input {
    min-height: 2.625rem;
  }
  input:disabled {
    background: var(--editor-surface);
    color: var(--muted);
  }
  input[aria-invalid="true"] {
    border-color: var(--danger);
  }
  .facts {
    grid-column: 1/-1;
    display: flex;
    flex-wrap: wrap;
    gap: 0.5rem 0;
    margin: 0;
    padding: 0;
    list-style: none;
    color: var(--muted);
    font-size: 0.875rem;
  }
  .facts li + li {
    border-left: 1px solid var(--primary-border);
    padding-left: 1rem;
    margin-left: 1rem;
  }
  .columns {
    position: relative;
    flex: 1;
  }
  .columns::after {
    position: absolute;
    inset: 0 auto 0 50%;
    content: "";
    width: 1px;
    background: var(--border);
  }
  .people {
    min-width: 0;
  }
  .columns :global(:focus) {
    scroll-margin-bottom: 6rem;
  }
  .settings {
    container-type: inline-size;
  }
  section {
    display: grid;
    gap: 1.125rem;
    padding-top: 1.5rem;
    margin-top: 1.5rem;
    border-top: 1px solid var(--border);
  }
  .limit {
    display: grid;
    grid-template-columns: 7rem 16rem minmax(0, 1fr);
    gap: 0.5rem 1rem;
    align-items: center;
  }
  .limit > span {
    font-weight: 550;
  }
  .amount,
  .protection,
  .protection > div,
  footer,
  footer .line {
    display: flex;
    align-items: center;
    gap: 0.75rem;
  }
  .amount label {
    font-weight: 450;
    color: var(--muted);
  }
  #attempts {
    width: 5.25rem;
    text-align: center;
  }
  .managed,
  .limit .field-error {
    grid-column: 2/-1;
  }
  .protection {
    flex-wrap: wrap;
    gap: 0.5rem 2rem;
  }
  .protection :global([role="switch"]) {
    text-align: left;
  }
  .protection > div {
    gap: 0.375rem;
  }
  footer {
    position: sticky;
    bottom: 0;
    z-index: 3;
    padding: 1rem 0;
    border-top: 1px solid var(--border);
    background: var(--surface);
    font-size: 0.9375rem;
    color: var(--muted);
  }
  footer .line {
    margin-left: auto;
    flex: none;
  }
  @container (width < 43rem) {
    .limit {
      grid-template-columns: 16rem minmax(0, 1fr);
    }
    .limit > span,
    .managed,
    .limit .field-error {
      grid-column: 1/-1;
    }
  }
  @container (width < 32rem) {
    .limit {
      grid-template-columns: minmax(0, 1fr);
    }
    .options {
      width: min(16rem, 100%);
    }
  }
  @media (width < 32rem) {
    footer {
      flex-direction: column;
      align-items: stretch;
      gap: 0.5rem;
      padding-block: 0.625rem;
      font-size: 0.875rem;
    }
    footer .line {
      margin-left: 0;
      gap: 0.5rem;
      flex-wrap: nowrap;
    }
    footer :is(.button, button) {
      min-width: 0;
      min-height: 2.75rem;
      padding-inline: 0.5rem;
      font-size: 0.875rem;
      white-space: normal;
    }
    footer .primary {
      flex: 1;
    }
    .columns :global(:focus) {
      scroll-margin-bottom: 8rem;
    }
  }
  @media (max-width: 72rem) {
    .columns,
    .identity {
      grid-template-columns: minmax(0, 1fr);
      gap: 1.5rem;
    }
    .columns::after {
      display: none;
    }
    .people {
      padding-top: 1.5rem;
      border-top: 1px solid var(--border);
    }
  }
</style>
