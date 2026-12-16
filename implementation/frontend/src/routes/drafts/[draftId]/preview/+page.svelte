<script lang="ts">
  import { onDestroy } from "svelte";
  import type { PageProps } from "./$types";
  import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
  import { failureText } from "$lib/ts/backend-result";
  import type { Answer } from "$lib/ts/backend/questions";
  import type { DeliveredQuestion } from "$lib/ts/backend/test-taking";
  import { answerText } from "$lib/answers";
  import ContentReader from "$lib/components/content/ContentReader.svelte";
  import QuestionAnswer from "$lib/components/QuestionAnswer.svelte";
  import ConfirmAction from "$lib/components/ConfirmAction.svelte";
  import Cover from "$lib/components/draft/Cover.svelte";
  let { data }: PageProps = $props();
  const content = $derived(data.content);
  const settings = $derived(content.settings);
  const managed = $derived(settings.navigation === "SharedAndControlled");
  const token = $derived(data.account.token);
  let warning = $state(true);
  let error = $state("");
  let busy = $state(false);
  let seed = "";
  let questions = $state<DeliveredQuestion[]>([]);
  let index = $state(0);
  let pendingAnswer = $state<Answer>();
  let dirty = $state(false);
  let scores = $state<(number | null)[]>([]);
  let phase = $state<"intro" | "active" | "submitting" | "finished">("intro");
  const current = $derived(questions[index]);
  let confirmation: ConfirmAction;
  let seconds = $state(0);
  let deadlines = $state<(number | undefined)[]>([]);
  let now = $state(Date.now());
  const questionSeconds = $derived.by(() => {
    const deadline = deadlines[index];
    return deadline == null ? undefined : Math.max(0, Math.ceil((deadline - now) / 1000));
  });
  function openQuestion() {
    now = Date.now();
    if (current.questionDurationSeconds) deadlines[index] ??= now + 1000 * current.questionDurationSeconds;
  }
  let clock: ReturnType<typeof setInterval> | undefined;
  let finished = $state(0);
  const visible = $derived(
    settings.resultVisibility.mode === "Visible" ||
      (settings.resultVisibility.mode === "VisibleAfterDate" &&
        Date.parse(settings.resultVisibility.at ?? "") <= finished)
  );
  const showKey = $derived(
    ["AfterAttempt", "AfterSession"].includes(settings.correctAnswersVisibility.mode) ||
      (settings.correctAnswersVisibility.mode === "AfterDate" &&
        Date.parse(settings.correctAnswersVisibility.at ?? "") <= finished)
  );
  const total = $derived(questions.reduce((sum, q) => sum + q.maxScore, 0));
  const points = $derived(scores.reduce<number>((sum, n) => sum + (n ?? 0), 0));
  onDestroy(() => clearInterval(clock));
  async function start() {
    if (busy) return;
    busy = true;
    error = "";
    seed = crypto.randomUUID();
    try {
      const result = await drafts.preview(fetch, token, content, seed);
      if (!result.isOk) {
        error = [failureText(result), ...Object.values("fields" in result ? (result.fields ?? {}) : {}).flat()].join(
          " "
        );
        return;
      }
      index = 0;
      questions = result.items;
      phase = "active";
      pendingAnswer = undefined;
      dirty = false;
      deadlines = [];
      openQuestion();
      seconds = settings.attemptDurationSeconds ?? 0;
      const deadline = seconds && !managed ? now + seconds * 1000 : undefined;
      clock = setInterval(() => {
        now = Date.now();
        if (deadline !== undefined) {
          seconds = Math.max(0, Math.ceil((deadline - now) / 1000));
          if (!seconds) void finish(true);
        }
      }, 250);
    } finally {
      busy = false;
    }
  }
  async function capture() {
    if (
      questionSeconds !== 0 &&
      dirty &&
      !pendingAnswer &&
      !(await confirmation.ask({
        title: "Продолжить без ответа?",
        message: "Ответ заполнен не полностью и не будет учтён.",
        accept: "Продолжить"
      }))
    )
      return false;
    if (phase !== "active") return false;
    if (questionSeconds !== 0 && pendingAnswer && (current.answer == null || settings.allowAnswerEditing))
      current.answer = $state.snapshot(pendingAnswer);
    dirty = false;
    pendingAnswer = undefined;
    return true;
  }
  async function move(step: number) {
    if (await capture()) {
      index += step;
      openQuestion();
    }
  }
  async function finish(timeout = false) {
    if (busy) return;
    if (phase === "active") {
      if (!timeout && !(await capture())) return;
      if (timeout && pendingAnswer && questionSeconds !== 0) current.answer = $state.snapshot(pendingAnswer);
      clearInterval(clock);
      finished = Date.now();
      phase = "submitting";
    }
    busy = true;
    error = "";
    try {
      const answers: Record<string, Answer> = {};
      for (const q of questions) if (q.answer != null) answers[q.questionId] = q.answer;
      const result = await drafts.score(fetch, token, content, seed, answers);
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      scores = result.scores;
      phase = "finished";
    } finally {
      busy = false;
    }
  }
</script>

<ConfirmAction bind:this={confirmation} />
<svelte:head><title>Предпросмотр · {content.name || "Без названия"}</title></svelte:head>
<div class="stack">
  <div class="spread">
    <h1>{content.name || "Без названия"}</h1>
    <a href={"/drafts/" + data.id + "?tab=publication"}>Вернуться в редактор</a>
  </div>
  {#if managed && warning}<div class="notice spread">
      <span
        >В реальной сессии вопросами управляет преподаватель. Здесь вы переходите между ними сами. Таймер запускается
        при первом открытии вопроса.</span
      ><button onclick={() => (warning = false)}>Закрыть</button>
    </div>{/if}
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if phase === "intro"}
    <div class="intro">
      <div class="stack">
        <h2>Пробная попытка</h2>
        <p>Вопросов в варианте: {content.structure.length}</p>
        <p class="quiet">Результаты этой попытки не попадут в ведомость.</p>
        <div>
          <button class="primary" onclick={start} disabled={busy}>{busy ? "Подготовка…" : "Начать тест"}</button>
        </div>
      </div>
      <Cover value={content.cover} {token} />
    </div>
  {:else if phase === "active"}
    <div class="spread">
      <h3>Вопрос {index + 1} из {questions.length}</h3>
      {#if questionSeconds === 0}<strong role="status">Время на вопрос истекло</strong>
      {:else if questionSeconds !== undefined}<strong role="timer"
          >На вопрос {Math.floor(questionSeconds / 60)}:{String(questionSeconds % 60).padStart(2, "0")}</strong
        >{/if}
      {#if !managed && settings.attemptDurationSeconds != null}<strong role="timer"
          >На попытку {Math.floor(seconds / 60)}:{String(seconds % 60).padStart(2, "0")}</strong
        >{/if}
    </div>
    {#key current.questionId}
      <ContentReader value={current} {token} />
      <QuestionAnswer
        {token}
        question={current}
        bind:pendingAnswer
        bind:dirty
        allowAnswerEditing={settings.allowAnswerEditing}
        inline={questionSeconds === 0}
        locked={questionSeconds === 0 || (!settings.allowAnswerEditing && current.answer != null)}
        save={async (answer) => {
          current.answer = answer;
        }}
      />
    {/key}
    <div class="line">
      {#if settings.navigation !== "OnlyForward"}<button disabled={!index} onclick={() => move(-1)}>Назад</button
        >{:else}<small>Только вперёд. Вернуться к предыдущему вопросу нельзя.</small>{/if}
      <button onclick={() => move(1)} disabled={index + 1 === questions.length}>Вперёд</button>
      <button onclick={() => finish()}>Завершить попытку</button>
    </div>
  {:else if phase === "submitting"}
    {#if busy}<p role="status">Проверяем ответы…</p>{:else}<div>
        <button onclick={() => finish()}>Повторить проверку</button>
      </div>{/if}
  {:else}
    <div class="spread">
      <h2>Результаты</h2>
      <button onclick={start} disabled={busy}>Пройти ещё раз</button>
    </div>
    {#if scores.includes(null)}<p>На проверке. В тесте есть ответы, которые преподаватель оценивает вручную.</p>
    {:else if visible}<p>Итог: {Number(points.toFixed(2))} / {total}</p>{:else}<p>Итог пока скрыт</p>{/if}
    <ul class="rows">
      {#each questions as q, i (q.questionId)}
        <li class="stack">
          <h3>Вопрос {i + 1}</h3>
          <ContentReader value={q} {token} />
          <p>Ваш ответ: {answerText(q.answerPresentation, q.answer)}</p>
          {#if showKey}
            {@const expected = content.questions.find((item) => item.questionId === q.questionId)?.expectedAnswer}
            {#if expected != null}<p>Эталон: {answerText(q.answerPresentation, expected)}</p>{/if}
          {/if}
        </li>
      {/each}
    </ul>
  {/if}
</div>

<style>
  .intro {
    display: grid;
    grid-template-columns: minmax(0, 1.55fr) minmax(0, 1fr);
    gap: 3rem;
    padding-top: 1rem;
  }
  p {
    overflow-wrap: anywhere;
  }
</style>
