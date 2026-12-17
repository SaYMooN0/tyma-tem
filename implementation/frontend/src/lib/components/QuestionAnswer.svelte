<script lang="ts">
  import { page } from "$app/state";
  import { recovery } from "$lib/ts/recovery";
  import { getContext, untrack } from "svelte";
  import { protectedContent, rotateQuestion } from "./session/protection";
  const protectedNow = getContext<(() => boolean) | undefined>(protectedContent);
  import { sameAnswer } from "../answers";
  import type { Answer } from "../ts/backend/questions";
  import type { DeliveredQuestion } from "../ts/backend/test-taking";
  import { Tick02Icon } from "$lib/icons/ui";
  import Icon from "./Icon.svelte";
  import ChoiceView from "./ChoiceView.svelte";
  import Ordering from "./answer/Ordering.svelte";
  import Matching from "./answer/Matching.svelte";
  import Classification from "./answer/Classification.svelte";
  import { emptyAnswer, validAnswer } from "./answer/response";

  interface Props {
    dirty?: boolean;
    pendingAnswer?: Answer;
    attemptId?: string;
    token: string;
    inline?: boolean;
    managed?: boolean;
    saveFailed?: boolean;
    question: DeliveredQuestion;
    allowAnswerEditing: boolean;
    locked: boolean;
    save: (answer: Answer) => Promise<void>;
  }
  let {
    attemptId,
    token,
    inline = false,
    managed = false,
    saveFailed = false,
    question,
    allowAnswerEditing,
    locked,
    save,
    pendingAnswer = $bindable(),
    dirty = $bindable(false)
  }: Props = $props();
  const view = $derived(question.answerPresentation);
  const backup = untrack(() =>
    recovery<{ answer: Answer; before: Answer | null }>(
      page.data.account?.user.userId,
      "answer." + attemptId + "." + question.questionId
    )
  );
  function draft() {
    if (!attemptId || (!allowAnswerEditing && question.answer != null)) return;
    const saved = backup.read();
    if (!saved || !validAnswer(view, saved.answer, true)) return;
    // Do not automatically submit a stale draft over an answer accepted in another window.
    if (saved.before == null ? question.answer == null : sameAnswer(saved.before, question.answer)) return saved.answer;
  }
  const restored = untrack(draft);
  let value = $state<Answer>(untrack(() => restored ?? question.answer ?? emptyAnswer(view)));
  let touched = $state(restored !== undefined);
  let saving = $state(false);
  let storageError = $state(false);
  const differs = $derived(!sameAnswer(value, question.answer));
  const complete = $derived(validAnswer(view, value));
  const disabled = $derived(locked || saving);
  const selected = $derived(Array.isArray(value) ? value : []);
  const pairs = $derived(typeof value === "object" && !Array.isArray(value) ? value : {});
  const text = $derived(typeof value === "string" ? value : "");

  $effect(() => {
    const answer = question.answer;
    if (answer != null && (!allowAnswerEditing || !touched)) value = answer;
    if (!differs) touched = false;
    dirty = differs && touched;
    pendingAnswer = complete ? $state.snapshot(value) : undefined;
    if (!attemptId) return;
    storageError = !backup.write(touched && differs ? { answer: value, before: answer ?? null } : undefined);
  });
  function change(next: Answer) {
    if (disabled) return;
    touched = true;
    value = next;
  }
  function revert() {
    touched = false;
    value = question.answer ?? emptyAnswer(view);
  }
  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (disabled || !complete || !differs) return;
    saving = true;
    touched = true;
    try {
      await save($state.snapshot(value));
    } finally {
      saving = false;
    }
  }
</script>

<form id={managed ? "managed-answer" : undefined} class="stack" onsubmit={submit} aria-busy={saving}>
  <fieldset class="stack" {disabled} aria-label="Ответ" use:rotateQuestion={protectedNow?.() ?? false}>
    {#if view.kind === "FreeInput"}
      <label>
        <span class="spread">Ваш ответ <small>{text.length} / 4000</small></span>
        <textarea
          rows="2"
          maxlength="4000"
          value={text}
          placeholder="Введите текст или число"
          aria-invalid={touched && !complete}
          oninput={(event) => change(event.currentTarget.value)}
        ></textarea>
      </label>
      {#if touched && !complete}<small class="field-error" role="alert"
          >Введите текст или число. Одних пробелов недостаточно.</small
        >{/if}
    {:else if view.kind === "SingleChoice" || view.kind === "MultipleChoice"}
      <p class="quiet">
        {view.kind === "SingleChoice" ? "Выберите один вариант" : "Выберите один или несколько вариантов"}
      </p>
      <div class="choices">
        {#each view.choices as option (option.id)}
          <label class="option">
            {#if view.kind === "SingleChoice"}
              <input
                type="radio"
                name={question.questionId}
                checked={value === option.id}
                onchange={() => change(option.id)}
              />
            {:else}
              <input
                type="checkbox"
                checked={selected.includes(option.id)}
                onchange={(event) =>
                  change(
                    event.currentTarget.checked ? [...selected, option.id] : selected.filter((id) => id !== option.id)
                  )}
              />
            {/if}
            <ChoiceView {option} {token} {attemptId} />
          </label>
        {/each}
      </div>
    {:else if view.kind === "Matching"}
      <Matching {view} {pairs} {token} {attemptId} locked={disabled} {change} />
    {:else if view.kind === "Classification"}
      <Classification {view} {pairs} {token} {attemptId} locked={disabled} {change} />
    {:else if view.kind === "Ordering"}
      <Ordering order={selected} choices={view.choices} {token} {attemptId} locked={disabled} {change} />
    {/if}
  </fieldset>
  {#if !inline && (!managed || dirty)}
    <div class="line actions">
      {#if !managed}<button class:primary={!attemptId} disabled={disabled || !complete || !differs}>
          {saving ? "Сохраняем…" : saveFailed ? "Повторить сохранение" : "Сохранить ответ"}
        </button>{/if}
      {#if dirty}<button type="button" class="cancel" {disabled} onclick={revert}>Отменить изменения</button>{/if}
      <small role="status" class:saved={!differs}>
        {#if !differs}<Icon data={Tick02Icon} />Ответ сохранён
        {:else if !saving}
          {#if touched && !complete}Ответ не закончен
          {:else if saveFailed}<span class="field-error">Ответ не отправлен. Повторите сохранение.</span>
          {:else if managed}Сохраните ответ до смены вопроса
          {:else if touched}Ответ сохранится при переходе
          {:else if view.kind === "Ordering"}Если порядок верный, сохраните его{/if}
        {/if}
      </small>
    </div>
  {/if}
  {#if storageError && dirty}<small role="alert"
      >Не удалось сохранить черновик в браузере. Отправьте ответ до перезагрузки.</small
    >{/if}
</form>

<style>
  .choices {
    display: grid;
    gap: 0.625rem;
  }
  .option {
    display: flex;
    align-items: center;
    gap: 1rem;
    padding: 1rem 1.25rem;
    min-height: 3.75rem;
    border: 1px solid var(--border-strong);
    border-radius: var(--radius-large);
    font-size: 1rem;
    font-weight: 450;
  }
  .option:has(input:enabled) {
    cursor: pointer;
  }
  .option:has(input:enabled):hover {
    background: var(--editor-surface);
    border-color: var(--primary);
  }
  .option:has(input:checked) {
    background: var(--primary-tint);
    border-color: var(--primary);
    box-shadow: inset 0 0 0 1px var(--primary);
  }
  .option:has(input:focus-visible) {
    outline: 0.1875rem solid var(--primary);
    outline-offset: 0.1875rem;
  }
  .option input {
    width: 1.25rem;
    height: 1.25rem;
    cursor: inherit;
  }
  label {
    font-size: 1rem;
    gap: 0.75rem;
  }
  textarea {
    min-height: 4.5rem;
    max-height: 40dvh;
    field-sizing: content;
  }
  textarea[aria-invalid="true"] {
    border-color: var(--danger);
  }
  .actions {
    min-height: 2.75rem;
  }
  .actions button {
    min-height: 2.625rem;
  }
  .cancel {
    border: 0;
  }
  .saved {
    display: flex;
    align-items: center;
    gap: 0.375rem;
    color: var(--success);
  }
  fieldset:disabled {
    opacity: 1;
  }
  @media (orientation: landscape) and (height <= 30rem) {
    /* Keep short paired choices together when both fit. Long options wrap to a full row. */
    .choices:has(> :nth-child(2):last-child) {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
    }
    .option {
      flex: 1 1 max-content;
      min-width: 0;
      max-width: 100%;
    }
  }
  @media (width < 38rem) {
    .stack {
      gap: 0.75rem;
    }
    .choices {
      gap: 0.5rem;
    }
    .actions {
      gap: 0.25rem;
    }
    .actions button {
      padding-inline: 0.5rem;
    }
    .actions small {
      flex-basis: 100%;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .option {
      transition:
        border-color var(--motion-color),
        background-color var(--motion-color);
    }
  }
</style>
