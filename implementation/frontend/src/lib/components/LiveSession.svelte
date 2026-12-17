<script lang="ts">
  import { setContext } from "svelte";
  import { protectedContent, restrictAttempt, rotateQuestion } from "./session/protection";
  import { onMount, tick } from "svelte";
  import { beforeNavigate, goto } from "$app/navigation";
  import { modes } from "$lib/ts/schedule";
  import { messageOf } from "$lib/api";
  import { ApiTestTakingService as taking, openAttempt, type Attempt, type Runtime } from "$lib/ts/backend/test-taking";
  import { ApiSessionsService as sessions, type Session } from "$lib/ts/backend/sessions";
  import type { Answer } from "$lib/ts/backend/questions";
  import { failureText } from "$lib/ts/backend-result";
  import ContentReader from "./content/ContentReader.svelte";
  import SubmissionReceipt from "./history/SubmissionReceipt.svelte";
  import { answerText } from "../answers";
  import { questionTimeLeft, secondsUntil } from "../managed";
  import { subscribe, type SessionUpdate } from "../session-stream";
  import { monitor } from "../monitoring-client";
  import ConfirmAction from "./ConfirmAction.svelte";
  import { logout } from "$lib/ts/navigation";
  import QuestionAnswer from "./QuestionAnswer.svelte";
  import AttemptProgress from "./session/AttemptProgress.svelte";
  import Icon from "./Icon.svelte";
  import { Clock01Icon } from "$lib/icons/ui";
  import Presentation from "./session/Presentation.svelte";
  import SessionHeader from "./session/SessionHeader.svelte";

  interface Props {
    token: string;
    selected: Session;
    teacher: boolean;
    onSessionChange: () => void;
  }
  let { token, selected, teacher, onSessionChange }: Props = $props();
  let live = $state<Runtime>();
  let work = $state<Attempt>();
  setContext(protectedContent, () => !!work?.obfuscationEnabled && !work?.finishedAt && !teacher);
  $effect(() => {
    if (!teacher && work?.blockSuspiciousActions && !work.finishedAt) return restrictAttempt(document);
  });
  let connection = $state<"idle" | "connecting" | "connected" | "reconnecting">("idle");
  let error = $state("");
  let failedAnswer = $state<string>();
  let monitoringIssue = $state("");
  let refreshError = $state("");

  let busy = $state(false);
  let dirty = $state(false);
  const exhausted = $derived(live?.remainingAttempts === 0 && !live.activeAttemptId);
  async function savePending(finishing = false) {
    if (!dirty || questionRemaining === 0 || (managed && run?.answerRevealed)) return true;
    if (!work || !currentQuestion || answerLocked) return false;
    const questionId = currentQuestion.questionId;
    const pending = pendingAnswer;
    if (pending === undefined) {
      if (!finishing && work.navigation === "FreeNavigation")
        return confirmation.ask({
          title: "Продолжить без сохранения?",
          message:
            "Ответ заполнен не полностью. К этому вопросу можно вернуться до сдачи. При сдаче будет учтён только сохранённый ответ.",
          accept: "Продолжить"
        });
      return false;
    }
    await saveAnswer(pending);
    await tick();
    return !error && !dirty && !locked && questionId === currentQuestion?.questionId;
  }
  let pendingAnswer = $state<Answer>();
  let confirmation: ConfirmAction;
  let leaving = false;
  beforeNavigate((nav) => {
    if (nav.willUnload || !nav.to) return;
    if (leaving || !dirty || !work || work.finishedAt || questionRemaining === 0) return;
    nav.cancel();
    const url = nav.to.url;
    void confirmation
      .ask({
        title: "Выйти из попытки?",
        message: "Изменения текущего ответа ещё не отправлены.",
        accept: "Выйти",
        danger: true
      })
      .then(async (ok) => {
        if (!ok) return;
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
  let loading = $state(true);
  let preparing = $state(false);
  let now = $state(Date.now());
  let timeBase = Date.now() - performance.now();
  function syncTime(serverTime: string) {
    const time = Date.parse(serverTime);
    if (Number.isFinite(time)) timeBase = time - performance.now();
    now = serverNow();
  }
  function serverNow() {
    return timeBase + performance.now();
  }
  let lifetime: AbortController;
  let eventStream: AbortController | undefined;
  let refreshing = false;
  let anotherUpdate = false;
  let attemptRead = 0;
  let lastRefresh = 0;
  let monitoringRefresh = 0;
  let renewOnSave = 0;
  function renewed(token: string) {
    monitoringToken = token;
    // Spread renewal across ordinary saves. A student who does not answer
    // still refreshes in time for the three-minute monitoring token.
    renewOnSave = Date.now() + 70000 + Math.random() * 65000;
    monitoringRefresh = Date.now() + 145000 + Math.random() * 10000;
  }
  let rosterUpdate: number | undefined;
  let opening = $state(false);
  let attemptRunId: string | undefined;
  let automaticStartRunId: string | undefined;
  let monitoredAttemptId: string | undefined;
  let drained: string | undefined;
  let monitoringToken: string | null | undefined;
  let collector: ReturnType<typeof monitor> | undefined;
  let startKey: string | undefined;
  let runKey: string | undefined;

  const run = $derived(live?.run);
  const managed = $derived(live?.navigation === "SharedAndControlled" || work?.navigation === "SharedAndControlled");
  const waiting = $derived(run?.currentPosition === -1);
  const closed = $derived(isClosed(live?.status ?? selected.status));
  const locked = $derived(busy || opening || connection === "reconnecting" || loading || Boolean(refreshError));
  const currentQuestion = $derived.by(() => {
    if (!work) return undefined;
    if (!managed || work.finishedAt)
      return work.questions.find((question) => question.position === work?.currentPosition);
    if (!live?.admitted || !run || waiting || closed) return undefined;
    return work.questions.find((question) => question.position === run.currentPosition);
  });
  const questionRemaining = $derived(run ? questionTimeLeft(run, now) : secondsUntil(work?.questionDeadline, now));
  const remaining = $derived(managed ? questionRemaining : secondsUntil(work?.deadline, now));
  const answerLocked = $derived(
    locked ||
      Boolean(work?.finishedAt) ||
      (work?.allowAnswerEditing === false && currentQuestion?.answer != null) ||
      remaining === 0 ||
      questionRemaining === 0 ||
      closed ||
      (managed && (!live?.admitted || !run?.acceptingAnswers || Boolean(run.paused)))
  );

  function isClosed(status: string) {
    return ["Cancelled", "Closing", "Finished", "FinishRequested"].includes(status);
  }

  function clearAttempt() {
    attemptRead++;
    work = undefined;
    attemptRunId = undefined;
    collector?.stop();
    collector = undefined;
    monitoredAttemptId = undefined;
  }

  function acceptAttempt(updated: Attempt, runId?: string) {
    syncTime(updated.serverTime);
    work = updated;
    attemptRunId = runId;
    if (updated.finishedAt || !updated.monitoringToken) {
      if (updated.monitoringToken) monitoringToken = updated.monitoringToken;
      if (updated.finishedAt && updated.monitoringToken && drained !== updated.attemptId) {
        drained = updated.attemptId;
        if (!collector)
          collector = monitor(
            updated,
            () => updated.monitoringToken,
            () => undefined,
            () => {},
            serverNow,
            true
          );
      }
      collector?.stop(Boolean(updated.finishedAt));
      collector = undefined;
      monitoredAttemptId = undefined;
      return;
    }
    renewed(updated.monitoringToken);
    if (monitoredAttemptId !== updated.attemptId) {
      collector?.stop();
      monitoredAttemptId = updated.attemptId;
      collector = monitor(
        updated,
        () => monitoringToken,
        () => currentQuestion?.questionId,
        (message) => {
          if (monitoredAttemptId === updated.attemptId) monitoringIssue = message;
        },
        serverNow
      );
    }
  }

  function confirmSubmission(active: Attempt) {
    const missing = active.questionCount - active.answeredCount;
    return confirmation.ask({
      title: "Сдать работу?",
      message:
        (dirty ? "Изменения текущего ответа не отправлены. " : "") +
        (missing > 0 ? "Вопросов без сохранённого ответа — " + missing + ". " : "") +
        "Изменить ответы после сдачи будет нельзя.",
      accept: "Сдать работу"
    });
  }
  async function loadAttempt(id: string) {
    const request = ++attemptRead;
    const runId = run?.runId;
    const cached = work?.attemptId === id ? work.preload : undefined;
    const data = await taking.attempt(fetch, token, id, lifetime.signal, cached);
    if (request !== attemptRead || lifetime.signal.aborted) return;
    if (data.isOk) acceptAttempt(data, runId);
    else refreshError = failureText(data);
  }

  async function onUpdate(event: SessionUpdate, reconnected: boolean) {
    if (lifetime.signal.aborted) return;
    if (reconnected || !live) return refresh();
    if (event.presence && teacher) {
      // A room may join or save at once. Refresh the teacher's counts at most twice a second.
      rosterUpdate ??= window.setTimeout(() => {
        rosterUpdate = undefined;
        void refresh();
      }, 500);
      return;
    }
    if (event.stateVersion <= live.stateVersion) return;
    const { run: next, serverTime, unlock } = event;
    if (
      teacher ||
      !work?.preload ||
      busy ||
      refreshing ||
      !next ||
      !serverTime ||
      !unlock ||
      work.finishedAt ||
      !live.admitted ||
      attemptRunId !== next.runId ||
      unlock.position !== next.currentPosition ||
      unlock.attemptId !== work.attemptId ||
      next.questionCount !== work.questionCount
    )
      return refresh();

    const request = ++attemptRead;
    opening = true;
    try {
      const updated = await openAttempt({
        ...work,
        isOk: true,
        serverTime,
        currentPosition: next.currentPosition,
        unlock
      });
      if (lifetime.signal.aborted || request !== attemptRead) return;
      if (!updated.isOk) return refresh();
      if (next.currentPosition !== work.currentPosition) error = "";
      work = updated;
      live = {
        ...live,
        stateVersion: event.stateVersion,
        run: next,
        status: next.paused ? "Paused" : "Running",
        serverTime
      };
      syncTime(serverTime);
      lastRefresh = Date.now();
      refreshError = "";
    } finally {
      opening = false;
    }
  }

  function syncSubscription() {
    const allowed =
      live && !closed && (teacher || (!managed && !work?.finishedAt && !exhausted) || (managed && live.admitted));
    if (!allowed) {
      eventStream?.abort();
      eventStream = undefined;
      connection = "idle";
      return;
    }
    if (eventStream) return;
    eventStream = new AbortController();
    connection = "connecting";
    void subscribe(selected.sessionId, token, eventStream.signal, (state) => (connection = state), onUpdate);
  }

  async function refresh() {
    anotherUpdate = true;
    if (refreshing) return;
    refreshing = true;
    try {
      while (anotherUpdate && !lifetime.signal.aborted) {
        anotherUpdate = false;
        const next = await taking.runtime(fetch, token, selected.sessionId, lifetime.signal);
        preparing = !live && !next.isOk && next.errKey.endsWith("NotFound");
        if (!next.isOk) {
          refreshError = next.errKey.endsWith("NotFound")
            ? "Сессия ещё готовится. Статус обновится автоматически."
            : failureText(next);
          loading = false;
          return;
        }
        refreshError = "";
        const changedRun = next.run != null && next.run.runId !== live?.run?.runId;
        if (next.run?.currentPosition !== live?.run?.currentPosition && !teacher) error = "";
        const justClosed = isClosed(next.status) && next.status !== live?.status;
        live = next;
        syncTime(next.serverTime);
        lastRefresh = Date.now();
        if (changedRun) {
          startKey = undefined;
          if (work?.navigation === "SharedAndControlled" && attemptRunId !== next.run?.runId) clearAttempt();
        }
        syncSubscription();
        if (teacher) {
          if ((justClosed && !isClosed(selected.status)) || next.assignmentRevision > selected.revision)
            onSessionChange();
        } else {
          const id = next.activeAttemptId ?? work?.attemptId;
          if (id) await loadAttempt(id);
        }
        loading = false;
        if (
          !teacher &&
          !busy &&
          next.admitted &&
          next.canStart &&
          !next.activeAttemptId &&
          !work &&
          next.run &&
          next.run.currentPosition >= 0 &&
          automaticStartRunId !== next.run.runId
        ) {
          automaticStartRunId = next.run.runId;
          void startWork();
        }
      }
    } catch (reason) {
      if (!lifetime.signal.aborted) {
        refreshError = messageOf(reason);
        loading = false;
      }
    } finally {
      refreshing = false;
    }
  }

  async function action(runAction: () => Promise<void | "applied">) {
    if (busy) return;
    busy = true;
    error = "";
    failedAnswer = undefined;

    try {
      if ((await runAction()) !== "applied") await refresh();
    } catch (reason) {
      error = messageOf(reason);
      await refresh();
    } finally {
      busy = false;
    }
  }

  function sessionAction(command: "start" | "finish" | "cancel") {
    return action(async () => {
      const result = await sessions.command(fetch, token, selected.sessionId, command);
      if (!result.isOk) error = failureText(result);
    });
  }

  function control(relative: string, payload?: unknown, key?: string) {
    return action(async () => {
      const result = await taking.control(fetch, token, selected.sessionId, relative, payload, key);
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      if (relative === "runs") runKey = undefined;
    });
  }

  function startWork() {
    startKey ??= crypto.randomUUID();
    const runId = run?.runId;
    return action(async () => {
      const started = await taking.start(fetch, token, selected.sessionId, startKey ?? crypto.randomUUID());
      if (!started.isOk) {
        error = failureText(started);
        return;
      }
      startKey = undefined;
      if (lifetime.signal.aborted || run?.runId !== runId) return;
      attemptRead++;
      acceptAttempt(started, runId);
      if (!live || started.finishedAt || (managed && started.currentPosition !== run?.currentPosition)) return;
      live.activeAttemptId = started.attemptId;
      syncSubscription();
      return "applied" as const;
    });
  }

  function saveAnswer(answer: Answer) {
    const questionId = currentQuestion?.questionId;
    if (!work || !questionId || answerLocked) return Promise.resolve();
    const id = work.attemptId;
    return action(async () => {
      const renew = monitoredAttemptId === id && Date.now() >= renewOnSave;
      const result = await taking.save(fetch, token, id, questionId, answer, renew);
      if (!result.isOk) {
        failedAnswer = questionId;
        error = failureText(result);
        return;
      }
      if (!work || work.finishedAt || work.attemptId !== id || currentQuestion?.questionId !== questionId) return;
      attemptRead++;
      syncTime(result.serverTime);
      if (result.monitoringToken) {
        renewed(result.monitoringToken);
        work.monitoringToken = result.monitoringToken;
      }
      work.answeredCount = result.answeredCount;
      work.answeredPositions = result.answeredPositions;
      currentQuestion.answer = answer;
      return "applied" as const;
    });
  }

  async function navigation(position: number) {
    if (managed || locked || closed || !(await savePending())) return;
    if (
      work?.navigation === "OnlyForward" &&
      currentQuestion?.answer == null &&
      questionRemaining !== 0 &&
      !(await confirmation.ask({
        title: "Пропустить вопрос без ответа?",
        message: "Вернуться к нему будет нельзя.",
        accept: "Пропустить"
      }))
    )
      return;
    if (!work || work.finishedAt || locked || closed) return;
    const id = work.attemptId;
    return action(async () => {
      const result = await taking.position(fetch, token, id, position, work?.preload);
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      if (!work || work.finishedAt || work.attemptId !== id || result.finishedAt) return;
      attemptRead++;
      syncTime(result.serverTime);
      work = { ...result, monitoringToken: work.monitoringToken };
      return "applied" as const;
    });
  }

  async function finish() {
    const attempt = work?.attemptId;
    if (!work || locked || closed) return;
    if (!(await savePending(true))) return;
    if (
      work &&
      work.attemptId === attempt &&
      !work.finishedAt &&
      (await confirmSubmission(work)) &&
      !locked &&
      !closed &&
      work?.attemptId === attempt &&
      !work?.finishedAt
    )
      void submit();
  }

  function submit() {
    if (!work) return;
    const id = work.attemptId;
    return action(async () => {
      void collector?.flush();
      const result = await taking.submit(fetch, token, id);
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
    });
  }

  onMount(() => {
    lifetime = new AbortController();
    void refresh();
    const timer = setInterval(() => {
      now = serverNow();
    }, 250);
    const recovery = setInterval(() => {
      if (busy || opening) return;
      if (
        connection !== "connected" ||
        refreshError ||
        Date.now() - lastRefresh >= (waiting ? 5000 : 15000) ||
        (monitoredAttemptId && Date.now() >= monitoringRefresh)
      )
        void refresh();
    }, 3000);
    document.addEventListener(
      "visibilitychange",
      () => {
        if (!document.hidden && !busy) void refresh();
      },
      { signal: lifetime.signal }
    );
    window.addEventListener("online", () => void refresh(), { signal: lifetime.signal });
    return () => {
      lifetime.abort();
      clearTimeout(rosterUpdate);
      eventStream?.abort();
      collector?.stop();
      clearInterval(timer);
      clearInterval(recovery);
    };
  });

  const statusLabels: Record<string, string> = {
    Open: "Запланирована",
    Scheduled: "Запланирована",
    Preparing: "Подготовка",
    Ready: "Готова к запуску",
    Running: "Идёт прохождение",
    Paused: "Пауза",
    Finished: "Завершена",
    Cancelled: "Отменена",
    Closing: "Закрывается",
    FinishRequested: "Закрывается"
  };

  const studentStatus = $derived(
    managed && run && !live?.admitted
      ? "Нужен код подключения"
      : work?.finishedAt || exhausted
        ? "Работа сдана"
        : !managed && !work && live?.canStart
          ? "Можно начать"
          : waiting
            ? "Ожидание первого вопроса"
            : (statusLabels[live?.status ?? selected.status] ?? live?.status ?? selected.status)
  );
  function formatTime(seconds: number) {
    return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
  }
</script>

{#snippet countdown(seconds: number | undefined, paused: boolean)}
  {#if paused}<span class="numeric" role="status"
      >Пауза{seconds === undefined ? "" : ` · осталось ${formatTime(seconds)}`}</span
    >
  {:else if seconds === 0}<span role="status">Время вышло</span>
  {:else if seconds !== undefined}<span class="numeric" role="timer" aria-label="Оставшееся время"
      ><span class="time-label">Осталось&nbsp;</span>{formatTime(seconds)}</span
    >{/if}
{/snippet}

{#snippet connectedCount()}
  <p role="status">Подключилось студентов <strong class="numeric">{live?.connectedStudentCount ?? 0}</strong></p>
{/snippet}

<section
  class="live"
  data-test={!teacher && work && !work.finishedAt ? "" : undefined}
  aria-labelledby="active-session-title"
>
  {#if teacher}
    {@const state = live?.status ?? selected.status}
    <SessionHeader session={selected} status={state} label={statusLabels[state] ?? state} {connection} />
  {:else}
    <header class="summary">
      <div class="title">
        <h1 tabindex="-1" id="active-session-title" title={selected.name}>{selected.name}</h1>
        <div class="line">
          {#if !loading}
            <small role="status"
              >{work && !work.finishedAt && currentQuestion
                ? managed
                  ? "Вопросы переключает преподаватель"
                  : modes[work.navigation]
                : studentStatus}</small
            >
          {/if}
          {#if connection !== "idle" && !work?.finishedAt && !exhausted}
            <small
              role="status"
              class:connected={connection === "connected" && !refreshError}
              class:warning={connection === "reconnecting" || !!refreshError}
            >
              {connection === "reconnecting" || refreshError
                ? "Связь потеряна. Повторяем подключение…"
                : connection === "connected"
                  ? "Подключено"
                  : "Подключаемся…"}
            </small>
          {/if}
        </div>
      </div>
      {#if currentQuestion && !work?.finishedAt}
        <div class="timers" class:extended={!!run?.paused || (!managed && questionRemaining !== undefined)}>
          {#if questionRemaining !== undefined || remaining !== undefined || run?.paused}<Icon
              data={Clock01Icon}
              size={22}
            />{/if}
          {#if !managed && questionRemaining !== undefined}
            {#if questionRemaining === 0}<strong role="status">Время на вопрос истекло</strong>
            {:else}<strong role="timer">На вопрос {formatTime(questionRemaining)}</strong>{/if}
            {#if remaining === 0}<strong role="status">Время попытки истекло</strong>
            {:else if remaining !== undefined}<strong role="timer">На попытку {formatTime(remaining)}</strong>{/if}
          {:else}
            {@render countdown(remaining, Boolean(run?.paused))}
          {/if}
        </div>
      {/if}
    </header>
    {#if monitoringIssue && work && !work.finishedAt}<small role="status">{monitoringIssue}</small>{/if}
  {/if}
  {#if loading}<p role="status">Загрузка сессии…</p>{/if}
  {#if refreshError && refreshError !== error}<p class:error={!preparing} class:quiet={preparing} role="status">
      {refreshError}
    </p>{/if}
  {#if error}<p class="error" role="alert">{error}</p>{/if}

  {#if teacher}
    {#if live}
      <Presentation
        {live}
        {selected}
        {token}
        {closed}
        {locked}
        remaining={questionRemaining}
        {control}
        {busy}
        command={sessionAction}
        launch={() => {
          runKey ??= crypto.randomUUID();
          void control("runs", undefined, runKey);
        }}
      />
    {/if}
  {:else if !loading && (!work || work.finishedAt || (managed && !closed && (!live?.admitted || waiting)))}
    <div class="intro run-work stack">
      {#if managed && !closed && run && !live?.admitted}
        <p>
          Преподаватель запустил прохождение. <a href="/assignments#session-code">Введите код подключения</a> или отсканируйте
          QR-код.
        </p>
      {:else if managed && !closed && waiting && live?.admitted}
        <h2>Вы подключены</h2>
        <p>Первый вопрос появится автоматически, когда преподаватель откроет его.</p>
        {#if live.connectedStudentCount > 0}{@render connectedCount()}{:else}<p class="quiet" role="status">
            Уточняем число подключений…
          </p>{/if}
      {:else if !work || work.finishedAt}
        {#if work?.finishedAt || exhausted}
          <SubmissionReceipt
            {token}
            session={selected}
            {work}
            {closed}
            {managed}
            remaining={live?.remainingAttempts}
            canStart={live?.canStart}
          />
        {/if}
        {#if !managed && live?.canStart}<p>
            {modes[live.navigation ?? ""]}{#if live.attemptDurationSeconds}
              {" · На попытку " + formatTime(live.attemptDurationSeconds)}{/if}
          </p>{/if}
        {#if live?.remainingAttempts != null && !managed && !work?.finishedAt && !exhausted}<p>
            Осталось попыток: {live.remainingAttempts}
          </p>{/if}
        {#if live?.canStart && !closed}
          {#if managed && busy}<p role="status">Открываем вопрос…</p>{:else}
            <div>
              <button class:primary={!work?.finishedAt} disabled={locked} onclick={startWork}>
                {managed ? "Открыть вопрос" : work?.finishedAt ? "Начать новую попытку" : "Начать тест"}
              </button>
            </div>
          {/if}
        {:else if !work && !loading && !refreshError && !exhausted}
          <p class="quiet">{closed ? "Прохождение завершено." : "Начало теста пока недоступно."}</p>
        {/if}
      {/if}
    </div>
  {:else if work && currentQuestion}
    {@const active = work}
    {@const question = currentQuestion}
    <div class="run-shell">
      {#key active.attemptId + ":" + question.questionId}
        <div class="run-work" role="region" aria-label={"Вопрос " + (question.position + 1)}>
          <div class="student-question">
            <div class="condition" use:rotateQuestion={active.obfuscationEnabled && !active.finishedAt && !teacher}>
              <ContentReader value={question} {token} attemptId={active.attemptId} />
            </div>
            {#if (questionRemaining === 0 || run?.answerRevealed) && dirty}
              <p role="status" class="warning">
                Последние изменения не отправлены. Будет учтён только сохранённый ответ.
              </p>
            {/if}
            {#if managed && remaining !== 0 && !run?.paused && !run?.acceptingAnswers}
              <p role="status" class="warning">Приём ответов закрыт</p>
            {/if}
            <QuestionAnswer
              {token}
              {managed}
              bind:pendingAnswer
              bind:dirty
              attemptId={active.attemptId}
              {question}
              allowAnswerEditing={active.allowAnswerEditing}
              locked={answerLocked}
              inline={questionRemaining === 0 || (managed && !!run?.answerRevealed)}
              saveFailed={!!error && failedAnswer === question.questionId}
              save={saveAnswer}
            />
            {#if question.answer != null && !active.allowAnswerEditing}<small
                >Редактирование сохранённых ответов отключено.</small
              >{/if}
            {#if dirty && question.answer != null}<small
                >Сохранённый ответ — {answerText(question.answerPresentation, question.answer)}</small
              >{/if}
            {#if question.expectedAnswer != null || question.explanation != null}
              <div class="notice">
                {#if question.expectedAnswer != null}<p>
                    Эталон — {answerText(question.answerPresentation, question.expectedAnswer)}
                  </p>{/if}
                {#if question.explanation}<p class="question-text">{question.explanation}</p>{/if}
              </div>
            {/if}
          </div>
        </div>
      {/key}
      {#key active.attemptId}
        <AttemptProgress
          attempt={active}
          {busy}
          locked={locked || closed}
          navigate={navigation}
          {finish}
          incomplete={dirty &&
            questionRemaining !== 0 &&
            !run?.answerRevealed &&
            (answerLocked || pendingAnswer === undefined)}
        >
          {#if managed}
            {#if question.answer != null && !dirty}
              <small class="saved" role="status">Ответ сохранён</small>
            {:else if questionRemaining !== 0 && !run?.answerRevealed}
              <button class="primary" form="managed-answer" disabled={answerLocked || pendingAnswer === undefined}>
                {busy
                  ? "Сохраняем…"
                  : error && failedAnswer === question.questionId
                    ? "Повторить сохранение"
                    : "Сохранить ответ"}
              </button>
            {/if}
          {/if}
        </AttemptProgress>
      {/key}
    </div>
  {:else if !loading}
    <p role="status">{closed ? "Завершаем попытку…" : "Обновляем вопрос…"}</p>
  {/if}
</section>
<ConfirmAction bind:this={confirmation} />

<style>
  .live {
    display: flex;
    flex-direction: column;
    min-width: 0;
    min-height: 0;
    height: 100%;
  }
  .summary {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 1rem;
    padding-bottom: 1rem;
    border-bottom: 1px solid var(--border);
  }
  .title {
    display: grid;
    min-width: 0;
    gap: 0.375rem;
  }
  .title h1 {
    font-size: 1.5rem;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
  .connected {
    display: inline-flex;
    align-items: center;
    gap: 0.375rem;
  }
  .connected::before {
    content: "";
    width: 0.4375rem;
    height: 0.4375rem;
    background: var(--success);
    border-radius: 50%;
  }
  .saved {
    color: var(--success);
    font-weight: 600;
  }
  .warning {
    color: var(--warning);
  }
  .timers {
    display: flex;
    align-items: center;
    gap: 0.75rem;
    flex: none;
    color: var(--primary);
    font-size: 1.125rem;
    font-weight: 650;
  }
  .timers strong {
    font-weight: 650;
  }
  .timers [role="status"] {
    color: var(--warning);
  }
  .intro {
    grid-template-columns: minmax(0, 1fr);
    padding-block: clamp(1rem, 3vh, 2rem);
  }
  .student-question {
    display: grid;
    gap: 1.5rem;
    max-width: 52rem;
    margin: 0 auto;
    padding: clamp(1.5rem, 5vh, 3rem) 1rem 2rem;
  }
  .student-question > * {
    min-width: 0;
  }
  .condition :global(.rendered-text) {
    font-size: 1.5rem;
    line-height: 1.35;
    letter-spacing: -0.02em;
    font-weight: 600;
  }
  .condition :global(.preview-block:not(:first-child) .rendered-text) {
    font-size: 1.0625rem;
    letter-spacing: normal;
    font-weight: 400;
  }
  .condition :global(.rendered-source .katex-display) {
    overflow-x: auto;
  }
  @media (max-height: 50rem) {
    .student-question {
      padding-block: 1.5rem;
      gap: 1.25rem;
    }
    .student-question :global(label.option) {
      min-height: 3.25rem;
      padding-block: 0.75rem;
    }
  }
  @media (width < 56rem) {
    .summary {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto;
      gap: 0.25rem 0.75rem;
      padding-bottom: 0.625rem;
    }
    .title {
      display: contents;
    }
    .title h1 {
      font-size: 1.125rem;
    }
    .title .line {
      grid-column: 1/-1;
      gap: 0.125rem 0.625rem;
    }
    .title small {
      font-size: 0.8125rem;
    }
    .timers {
      grid-column: 2;
      grid-row: 1;
      gap: 0.375rem;
      font-size: 1rem;
    }
    .timers.extended {
      grid-column: 1/-1;
      grid-row: auto;
      flex-wrap: wrap;
      column-gap: 0.5rem;
      font-size: 0.875rem;
    }
    .timers :global(svg) {
      width: 1.125rem;
      height: 1.125rem;
    }
    .time-label {
      display: none;
    }
    .student-question {
      padding: 1rem 0.375rem;
      gap: 1rem;
    }
    .condition :global(.rendered-text) {
      font-size: 1.25rem;
    }
    .student-question :global(label.option) {
      min-height: 3rem;
      padding: 0.625rem 0.875rem;
      gap: 0.75rem;
    }
  }
  @media (orientation: landscape) and (height <= 30rem) {
    .live[data-test] .summary {
      padding-bottom: 0.375rem;
    }
    .student-question {
      padding-block: 0.5rem;
      gap: 0.5rem;
    }
    .condition :global(.rendered-text) {
      font-size: 1.125rem;
    }
    .student-question :global(.stack) {
      gap: 0.5rem;
    }
    .student-question :global(label.option) {
      min-height: 2.75rem;
      padding-block: 0.5rem;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .student-question {
      animation: appear var(--motion-move);
    }
    @keyframes appear {
      from {
        opacity: 0.5;
        transform: translateY(0.375rem);
      }
    }
  }
</style>
