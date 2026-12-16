<script lang="ts">
  import { tick } from "svelte";
  import { duration } from "$lib/monitoring/format";
  import { localTime } from "$lib/api";
  import { modes } from "$lib/ts/schedule";
  import { conditions } from "./roster";
  import { phaseLabels, questionPhase, sessionActions } from "./presentation";
  import type { Runtime } from "$lib/ts/backend/test-taking";
  import type { Session } from "$lib/ts/backend/sessions";
  import Roster from "./Roster.svelte";
  import ProjectedQuestion from "./ProjectedQuestion.svelte";
  import JoinInvitation from "../JoinInvitation.svelte";
  import Dialog from "../Dialog.svelte";
  import ConfirmAction from "../ConfirmAction.svelte";
  import Icon from "../Icon.svelte";
  import { ArrowRight02Icon, UserGroupIcon } from "$lib/icons/ui";

  let {
    live,
    selected,
    token,
    closed,
    locked,
    remaining,
    busy,
    command,
    launch,
    control
  }: {
    live: Runtime;
    selected: Session;
    token: string;
    closed: boolean;
    locked: boolean;
    remaining?: number;
    busy: boolean;
    command: (action: "start" | "finish" | "cancel") => void;
    launch: () => void;
    control: (action: string, payload?: unknown) => Promise<void>;
  } = $props();

  let roster: Dialog;
  let confirmation: ConfirmAction;
  let showPeople = $state(false);
  const people = $derived(live.participants ?? []);
  const run = $derived(closed ? undefined : live.run);
  const waiting = $derived(run?.currentPosition === -1);
  const last = $derived(run && run.currentPosition + 1 === run.questionCount);
  const phase = $derived(run ? questionPhase(run, remaining) : undefined);
  const canAct = $derived(!locked && phase !== "paused");
  const time = $derived(remaining == null || phase === "review" ? "" : formatTime(remaining));
  const ended = $derived(live.status === "Finished" || live.status === "Cancelled");
  const navigation = $derived(live.navigation ?? selected.navigation);
  const managed = $derived(navigation === "SharedAndControlled");
  const actions = $derived(sessionActions(live.status, managed, selected.start.mode === "Manual"));

  function formatTime(seconds: number) {
    return Math.floor(seconds / 60) + ":" + String(seconds % 60).padStart(2, "0");
  }

  async function endSession(action: "cancel" | "finish") {
    const cancel = action === "cancel";
    const label = cancel ? "Отменить сессию" : "Завершить сессию";
    const accepted = await confirmation.ask({
      title: label + "?",
      message: cancel
        ? "Студенты потеряют доступ к назначению. Восстановить сессию будет нельзя."
        : "Открытые попытки будут сданы автоматически. Начать новые попытки в этой сессии будет нельзя.",
      accept: label,
      danger: true
    });
    if (accepted && !locked && (cancel ? actions.canCancel : actions.canFinish)) command(action);
  }

  async function finish(id: string) {
    if (
      (await confirmation.ask({
        title: "Завершить прохождение?",
        message: "Все открытые работы будут сданы. Сессия останется открытой для следующего запуска.",
        accept: "Завершить прохождение",
        danger: true
      })) &&
      !locked &&
      run?.runId === id
    )
      await control("runs/" + id + "/finish");
  }
  async function reveal() {
    const id = run?.runId,
      position = run?.currentPosition;
    if (
      (await confirmation.ask({
        title: "Показать разбор?",
        message:
          "Студенты увидят разбор на экране и в своих попытках. Приём ответов на этот вопрос больше нельзя будет открыть.",
        accept: "Показать разбор"
      })) &&
      canAct &&
      run?.runId === id &&
      run?.currentPosition === position &&
      phase !== "review"
    )
      await control("reveal-current-answer");
  }
  async function openRoster() {
    showPeople = true;
    await tick();
    roster.open();
  }
</script>

{#snippet invitation()}
  {#if run?.joinCode}
    {#key run.runId}
      <JoinInvitation
        compact={!waiting}
        sessionId={selected.sessionId}
        code={run.joinCode}
        connected={live.connectedStudentCount}
        status={!waiting && phase ? phaseLabels[phase] + (time ? " · " + time : "") : undefined}
      />
    {/key}
  {/if}
{/snippet}

{#snippet rosterButton()}
  <button onclick={openRoster} aria-label="Показать список с ФИО" aria-haspopup="dialog"
    ><Icon data={UserGroupIcon} /><span class="roster-label">Показать список с ФИО</span><span class="roster-short"
      >ФИО</span
    ></button
  >
{/snippet}

<div class="run-shell">
  {#if run}
    <div class="summary" class:waiting>
      {#if waiting}
        <h2>Подключились <b class="numeric">{live.connectedStudentCount}</b></h2>
      {:else if phase}
        <h2 aria-live="polite">Вопрос {run.currentPosition + 1} <span>из {run.questionCount}</span></h2>
        <strong class:open={phase === "open"} role="status">{phaseLabels[phase]}</strong>
        {#if time}<b class="timer" class:urgent={remaining !== undefined && remaining <= 10} role="timer">{time}</b
          >{/if}
        {#if live.answeredStudentCount != null}
          <span class="response" role="status">Ответили <b class="numeric">{live.answeredStudentCount}</b></span>
        {:else}
          <span class="response">Подключились <b class="numeric">{live.connectedStudentCount}</b></span>
        {/if}
      {/if}
      <div class="tools">
        {#if !waiting}{@render invitation()}{/if}
        {@render rosterButton()}
      </div>
    </div>
    {#if !waiting}
      <div class="track" aria-hidden="true">
        <div style:width={(100 * (run.currentPosition + 1)) / run.questionCount + "%"}></div>
      </div>
    {/if}
  {/if}

  {#key run?.currentPosition}
    <div class="run-work" role="region" aria-label="Демонстрация теста">
      {#if run}
        {#if waiting}
          <div class="center">{@render invitation()}</div>
        {:else if run.question}
          <ProjectedQuestion question={run.question} {token} revealed={run.answerRevealed} />
        {/if}
      {:else}
        <div class="center">
          <div class="overview">
            {#if ended}
              <h2>{live.status === "Finished" ? "Сессия завершена" : "Сессия отменена"}</h2>
            {:else if closed}<h2>Завершаем сессию…</h2>
            {:else if live.status === "Preparing"}<h2>Готовим тест для участников…</h2>
            {:else if actions.planned}
              <h2>{actions.canStart ? "Ожидаем запуска" : "Сессия начнётся по расписанию"}</h2>
              {#if !actions.canStart && selected.start.at}<p>Начало · {localTime(selected.start.at)}</p>{/if}
              {#if managed && actions.canStart}<p>
                  Подготовьте сессию, чтобы запустить общее прохождение для группы.
                </p>{/if}
            {:else if managed}
              <h2>Всё готово к запуску</h2>
              <p>Запустите прохождение, чтобы показать аудитории QR-код. Первый вопрос откроете вы.</p>
            {:else}
              <h2>Самостоятельное прохождение</h2>
              <p>
                {modes[navigation ?? ""]} · {conditions(selected.maxAttempts)}{live.attemptDurationSeconds
                  ? " · На попытку " + duration(live.attemptDurationSeconds * 1000)
                  : ""}
              </p>
            {/if}
            {#if !closed && selected.end.at}<p>Окончание · {localTime(selected.end.at)}</p>{/if}
            <div class="stats">
              <span><b>{people.filter((p) => p.eligible).length}</b> Назначено</span>
              {#if !ended}
                <span><b>{live.connectedStudentCount}</b> Подключились</span>
                <span><b>{people.filter((p) => p.attemptId).length}</b> Проходят тест</span>
              {/if}
              <span><b>{live.completedStudentCount ?? 0}</b> Завершили</span>
            </div>
            {@render rosterButton()}
          </div>
        </div>
      {/if}
    </div>
  {/key}

  <footer class="run-bar" aria-label="Управление сессией" aria-busy={busy}>
    {#if actions.canCancel || actions.canFinish}
      <div class="run-actions ending">
        {#if actions.canCancel}
          <button class="danger" disabled={locked} onclick={() => endSession("cancel")}>Отменить сессию</button>
        {:else}
          <button class="danger" disabled={locked} onclick={() => endSession("finish")}>Завершить сессию</button>
        {/if}
        {#if run && !last}
          <button disabled={locked} onclick={() => finish(run.runId)}>Завершить прохождение</button>
        {/if}
      </div>
    {/if}
    {#if busy}<small role="status">Обновляем…</small>{/if}
    <div class="run-actions next" class:question={run && !waiting && phase !== "review"}>
      {#if run}
        {#if waiting}
          <button
            class="primary"
            disabled={locked || !run.questionCount}
            onclick={() => control("current-question", { position: 0 })}
            >Открыть первый вопрос<Icon data={ArrowRight02Icon} /></button
          >
        {:else}
          {#if phase !== "review"}
            <button
              class:primary={run.paused}
              disabled={locked || phase === "expired"}
              onclick={() => control(run.paused ? "resume" : "pause")}>{run.paused ? "Возобновить" : "Пауза"}</button
            >
            <button
              disabled={!canAct || phase === "expired"}
              onclick={() => control("answers-acceptance", { accepting: !run.acceptingAnswers })}
            >
              {run.acceptingAnswers && phase !== "expired" ? "Закрыть приём" : "Открыть приём"}
            </button>
            <button disabled={!canAct} onclick={reveal} aria-label="Показать разбор"
              ><span><span class="reveal-label">Показать&nbsp;</span>разбор</span></button
            >
          {/if}
          {#if last}
            <button class:primary={!run.paused} disabled={locked} onclick={() => finish(run.runId)}
              >Завершить прохождение</button
            >
          {:else}
            <button
              class:primary={!run.paused}
              disabled={!canAct}
              onclick={() => control("current-question", { position: run.currentPosition + 1 })}
            >
              Следующий вопрос<Icon data={ArrowRight02Icon} />
            </button>
          {/if}
        {/if}
      {:else if actions.canStart}
        <button class="primary" disabled={locked} onclick={() => command("start")}
          >{managed ? "Подготовить сессию" : "Начать сессию"}<Icon data={ArrowRight02Icon} /></button
        >
      {:else if actions.canLaunch}
        <button class="primary" disabled={locked} onclick={launch}
          >Запустить прохождение<Icon data={ArrowRight02Icon} /></button
        >
      {:else if live.status === "Finished"}
        <a class="button primary" href={"/sessions/" + selected.sessionId + "/results"}
          >Открыть ведомость<Icon data={ArrowRight02Icon} /></a
        >
      {:else if live.status === "Cancelled"}
        <a class="button" href="/sessions">К списку сессий</a>
      {:else if !managed && live.status === "Running"}
        <a class="button" href={"/sessions/" + selected.sessionId + "/results"}
          >Открыть ведомость<Icon data={ArrowRight02Icon} /></a
        >
      {/if}
    </div>
  </footer>
</div>

<ConfirmAction bind:this={confirmation} />
<Dialog bind:this={roster} label="Список участников" framed width="85rem" onclose={() => (showPeople = false)}>
  {#if showPeople}
    <Roster rows={people} id={selected.sessionId} {token} {closed} monitoring={selected.monitoringEnabled} />
  {/if}
</Dialog>

<style>
  .summary,
  .tools,
  .stats,
  .response {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 0.75rem 1.5rem;
  }
  .summary {
    padding: 0.75rem 0;
    border-top: 1px solid var(--border);
  }
  h2 {
    font-size: clamp(1.375rem, 1.65vw, 2rem);
  }
  h2 span,
  .response,
  .stats,
  p {
    color: var(--muted);
    font-weight: 450;
  }
  .response {
    gap: 0.5rem;
  }
  .response b,
  .stats b {
    color: var(--text);
    font-size: 1.35em;
  }
  .summary strong,
  .response {
    font-size: clamp(1rem, 1.25vw, 1.5rem);
  }
  .summary strong {
    font-weight: 550;
    color: var(--warning);
  }
  .summary .open {
    color: var(--success);
  }
  .timer {
    color: var(--primary);
    line-height: 1;
    font-size: clamp(2rem, 2.4vw, 3rem);
  }
  .timer.urgent {
    color: var(--danger);
  }
  .tools,
  .next {
    margin-left: auto;
  }
  .tools {
    gap: 0.5rem;
  }
  .track {
    flex: none;
    height: 0.25rem;
    border-radius: 0.25rem;
    background: var(--primary-tint);
  }
  .track div {
    height: 100%;
    border-radius: inherit;
    background: var(--primary);
  }
  .run-work:focus-visible {
    outline-offset: -0.1875rem;
  }
  .center {
    display: grid;
    align-items: center;
    min-height: 100%;
    padding: 1.5rem 0.5rem;
  }
  .overview {
    display: grid;
    gap: 0.75rem;
    justify-items: center;
    text-align: center;
    font-size: clamp(1rem, 1.25vw, 1.375rem);
  }
  .overview h2 {
    font-size: clamp(1.625rem, 2vw, 2.5rem);
  }
  .overview p {
    max-width: 48ch;
  }
  .stats {
    justify-content: center;
    gap: 1.25rem clamp(2rem, 4vw, 5rem);
    padding: clamp(1.5rem, 4vh, 3rem) 0;
    font-variant-numeric: tabular-nums;
  }
  .stats b {
    display: block;
    font-size: clamp(2.5rem, 3.75vw, 4.75rem);
  }
  button,
  .button {
    min-height: 2.625rem;
  }
  .run-bar {
    position: relative;
  }
  .run-bar small {
    position: absolute;
    inset-inline-end: 0;
    bottom: 100%;
    padding: 0.25rem 0.5rem;
    background: var(--surface);
  }
  .ending button {
    border-color: transparent;
  }
  .ending button:not(.danger) {
    color: var(--muted);
  }
  .ending .danger:hover:enabled {
    background: color-mix(in srgb, var(--danger) 7%, white);
  }
  @media (prefers-reduced-motion: no-preference) {
    .track div {
      transition: width var(--motion-move);
    }
  }

  .roster-short {
    display: none;
  }
  @media (max-width: 64rem) {
    .summary {
      gap: 0.25rem 0.75rem;
      padding: 0.375rem 0;
    }
    .summary h2 {
      font-size: 1.0625rem;
    }
    .summary strong,
    .response {
      font-size: 0.875rem;
    }
    .timer {
      font-size: 1.375rem;
    }
    .tools .roster-label {
      display: none;
    }
    .tools .roster-short {
      display: inline;
    }
    .tools button,
    .run-bar button,
    .run-bar .button {
      font-size: 0.8125rem;
      padding: 0.375rem 0.5rem;
      min-height: 2.5rem;
    }
    .tools,
    .run-bar,
    .run-bar .run-actions {
      gap: 0.375rem;
    }
    .run-bar {
      min-height: 0;
      padding-block: 0.5rem 0;
    }
    .ending button {
      padding-inline: 0.25rem;
    }
    .center {
      padding: 0.75rem 0.25rem;
    }
    .stats {
      gap: 1rem;
      padding: 1rem 0;
    }
    .stats b {
      font-size: 1.75rem;
    }
    .overview h2 {
      font-size: 1.25rem;
    }
  }
  @media (max-width: 41rem) {
    .tools button :global(svg) {
      display: none;
    }
    .summary {
      column-gap: 0.5rem;
    }
  }
  @media (max-width: 36rem) {
    .summary:not(.waiting)::before {
      content: "";
      order: 1;
      flex-basis: 100%;
      height: 0;
    }
    .summary strong {
      order: 2;
      flex: 1;
    }
    .summary .tools {
      order: 3;
    }
    .response {
      margin-left: auto;
      gap: 0.25rem;
    }
    .timer {
      margin-left: auto;
    }
    .run-bar .ending,
    .run-bar .next {
      width: 100%;
      justify-content: space-between;
    }
    .run-bar .next > * {
      flex: auto;
    }
    .run-bar .question button:last-child {
      flex-basis: 100%;
    }
    .reveal-label {
      display: none;
    }
    .question button > span::first-letter {
      text-transform: uppercase;
    }
    .run-bar .ending button {
      font-size: 0.8125rem;
      padding-inline: 0.125rem;
    }
    .stats {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
    }
  }
</style>
