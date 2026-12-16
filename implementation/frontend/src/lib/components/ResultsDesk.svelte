<script lang="ts">
  import { onMount } from "svelte";
  import { page as route } from "$app/state";
  import { beforeNavigate } from "$app/navigation";
  import { changeQuery } from "$lib/ts/navigation";
  import { failureText } from "$lib/ts/backend-result";
  import { ApiResultsService as results, type Results, type Grade } from "$lib/ts/backend/results";
  import { ApiGradingService as grading, type Grading } from "$lib/ts/backend/grading";
  import Journal from "./Journal.svelte";
  import ContentReader from "./content/ContentReader.svelte";
  import { answerText } from "../answers";
  import PageControls from "./PageControls.svelte";
  import { rosterPageSize, studentLabels } from "../student-directory.svelte";

  interface Props {
    token: string;
    sessionId: string;
  }
  let { token, sessionId }: Props = $props();
  let sheet = $state<Results>();
  const names = studentLabels(() => token);
  const participantPage = $derived(Math.max(1, Number(route.url.searchParams.get("p")) || 1));
  const selectedId = $derived(route.url.searchParams.get("attempt") || null);
  const queue = $derived(
    sheet?.participants.flatMap((p) => p.attempts.filter((a) => a.status === "Pending").map((a) => a.attemptId)) ?? []
  );
  const participantPages = $derived(Math.ceil((sheet?.participants.length ?? 0) / rosterPageSize));
  const page = $derived(Math.min(participantPage, Math.max(1, participantPages)));
  const visibleParticipants = $derived(
    (sheet?.participants ?? []).slice((page - 1) * rosterPageSize, page * rosterPageSize)
  );
  $effect(() => names.lookup(visibleParticipants.map((p) => p.studentId)));
  let work = $state<Grading>();

  let scores = $state<Record<string, number | undefined>>({});
  const unsaved = $derived(
    work?.questions.some((q) => scores[q.questionId] !== undefined && scores[q.questionId] !== q.score)
  );
  beforeNavigate(({ cancel, willUnload }) => {
    if (unsaved && (willUnload || !confirm("Выйти без сохранения баллов?"))) cancel();
  });
  let error = $state("");
  let notice = $state("");

  let saving = $state(false);

  const statusText: Record<string, string> = {
    NotTaken: "Не пройдено",
    Pending: "На проверке",
    Graded: "Проверено",
    Submitted: "Сдано"
  };
  function scoreText(value: Grade | null | undefined) {
    return value ? `${value.score} / ${value.maxScore}` : "—";
  }

  async function refresh() {
    const response = await results.sheet(fetch, token, sessionId);
    if (response.isOk) {
      sheet = response;
      connectionError = "";
    } else connectionError = failureText(response);
  }
  let connectionError = $state("");
  let next = $state<string>();
  let retry = $state(0);
  let selectionGeneration = 0;
  function isCurrent(generation: number, id: string | null) {
    return generation === selectionGeneration && id === selectedId;
  }
  function applyGrading(id: string, response: Grading) {
    if (response.attemptId !== id || response.sessionId !== sessionId) {
      error = "Полученные данные не относятся к выбранной попытке.";
      return false;
    }
    work = response;
    scores = Object.fromEntries(response.questions.map((q) => [q.questionId, q.score ?? undefined]));
    return true;
  }
  $effect(() => {
    void retry;
    const id = selectedId;
    const generation = selectionGeneration;
    saving = false;
    work = undefined;
    error = "";
    notice = "";
    next = undefined;
    let timer: number;
    if (id)
      void grading.read(fetch, token, id).then((response) => {
        if (!isCurrent(generation, id)) return;
        if (response.isOk) applyGrading(id, response);
        else if (response.errKey.endsWith("NotFound")) {
          error = "Работа ещё недоступна для проверки. Дождитесь сдачи и обработки результатов.";
          timer = window.setTimeout(() => retry++, 5000);
        } else error = failureText(response);
      });
    return () => {
      selectionGeneration++;
      clearTimeout(timer);
    };
  });
  async function submitGrade(event: SubmitEvent) {
    event.preventDefault();
    const id = selectedId;
    if (saving || !work || work.attemptId !== id || work.sessionId !== sessionId) return;
    const generation = selectionGeneration;
    saving = true;
    error = "";
    notice = "";
    next = undefined;
    try {
      const questionGrades = work.questions.flatMap((question) => {
        const score = scores[question.questionId];
        return score !== undefined && score !== question.score ? [{ questionId: question.questionId, score }] : [];
      });
      if (!questionGrades.length) return;
      const response = await grading.save(fetch, token, id, questionGrades);
      if (!isCurrent(generation, id)) return;
      if (!response.isOk) {
        error = failureText(response);
        return;
      }
      if (!applyGrading(id, response)) return;
      next = queue.find((attemptId) => attemptId !== id);
      notice = "Баллы сохранены";
      await refresh();
    } finally {
      if (isCurrent(generation, id)) saving = false;
    }
  }
  async function selectAttempt(studentId: string, attemptId: string) {
    if (saving || selectedId || !confirm("Выбрать эту попытку для итоговой оценки?")) return;
    const generation = selectionGeneration;
    saving = true;
    error = "";
    try {
      const response = await results.select(fetch, token, sessionId, studentId, attemptId);
      if (!isCurrent(generation, null)) return;
      if (!response.isOk) {
        error = failureText(response);
        return;
      }
      await refresh();
    } finally {
      if (isCurrent(generation, null)) saving = false;
    }
  }
  onMount(() => {
    void refresh();
    const timer = setInterval(refresh, 3000);
    return () => clearInterval(timer);
  });
</script>

<section class="panel stack">
  <div class="line spread">
    <h2>Ведомость</h2>
    <button onclick={refresh}>Обновить</button>
  </div>
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if connectionError}<p class="error" role="alert">{connectionError}</p>{/if}
  {#if selectedId}<div class="line">
      <button onclick={() => changeQuery("attempt", null)}>Вернуться к ведомости</button>
      {#if next}<button disabled={saving} onclick={() => changeQuery("attempt", next ?? null, false)}
          >Следующая работа</button
        >{/if}
    </div>
  {:else if sheet}
    {#if queue.length}<div>
        <button class="primary" onclick={() => changeQuery("attempt", queue[0], false)}
          >Проверить работы · {queue.length}</button
        >
      </div>{/if}
    <p>{sheet.sessionName}{sheet.finalized ? " · все сдачи учтены" : ""}</p>
    <div class="table-wrap">
      <table>
        <thead><tr><th>Студент</th><th>Состояние</th><th>Итог</th><th>Попытки</th></tr></thead>
        <tbody>
          {#each visibleParticipants as item (item.studentId)}
            <tr>
              <td class="break">{names.label(item.studentId)} <small>{item.groupId ?? ""}</small></td>
              <td>{statusText[item.status] ?? item.status}</td>
              <td>{scoreText(item.grade)}{item.overridden ? " · выбран вручную" : ""}</td>
              <td>
                {#each item.attempts as attempt (attempt.attemptId)}
                  <div class="line">
                    <button onclick={() => changeQuery("attempt", attempt.attemptId, false)}
                      >Попытка №{attempt.attemptNumber ?? "—"}</button
                    >
                    <span>{scoreText(attempt.grade)}</span>
                    {#if attempt.grade && item.selectedAttemptId !== attempt.attemptId}
                      <button disabled={saving} onclick={() => selectAttempt(item.studentId, attempt.attemptId)}
                        >Выбрать для итога</button
                      >
                    {/if}
                  </div>
                {:else}—{/each}
              </td>
            </tr>
          {:else}<tr><td colspan="4">Список участников пока пуст</td></tr>{/each}
        </tbody>
      </table>
    </div>
    <PageControls
      {page}
      pages={participantPages}
      label="Страницы ведомости"
      change={(value) => void changeQuery("p", String(value))}
    />
  {:else if !error}
    <p role="status">Загрузка ведомости…</p>
  {/if}
  {#if work && work.attemptId === selectedId && work.sessionId === sessionId}
    <div class="panel stack">
      <h3>{names.label(work.studentId, true)} · Попытка №{work.attemptNumber}</h3>
      <form class="stack" onsubmit={submitGrade}>
        {#each work.questions as question (question.questionId)}
          <div>
            <ContentReader value={question} {token} />
            <p>Ответ: {answerText(question.answerPresentation, question.studentAnswer)}</p>
            {#if question.expectedAnswer != null}<p>
                Эталон: {answerText(question.answerPresentation, question.expectedAnswer)}
              </p>{/if}
            <label
              >Баллы из {question.maxScore}
              <input
                type="number"
                disabled={saving}
                min="0"
                max={question.maxScore}
                step="any"
                bind:value={scores[question.questionId]}
              />
            </label>
          </div>
        {/each}
        <div><button class="primary" disabled={saving || !unsaved}>Сохранить баллы</button></div>
      </form>
      {#key work.attemptId}<Journal
          {token}
          {sessionId}
          attemptId={work.attemptId}
          questions={work.questions.map((q) => q.questionId)}
        />{/key}
    </div>{:else if selectedId && !error}<p role="status">Загружаем ответы…</p>
  {/if}
</section>
