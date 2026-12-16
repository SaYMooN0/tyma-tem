<script lang="ts">
  import { kinds, type Question } from "$lib/ts/backend/questions";
  import { Copy01Icon, Delete02Icon } from "$lib/icons/ui";
  import Dialog from "../Dialog.svelte";
  import Icon from "../Icon.svelte";
  import QuestionTimer from "./QuestionTimer.svelte";
  import { changeKind, losesAnswers, questionKinds } from "./questions";

  interface Props {
    question: Question;
    managed: boolean;
    duplicate: () => void;
    disabled: boolean;
    atLimit: boolean;
    remove: () => void;
  }
  let { question = $bindable(), managed, remove, duplicate, disabled, atLimit }: Props = $props();
  let confirmation: Dialog;
  let next = $state<Question>();
  function updateKind(select: HTMLSelectElement) {
    const kind = kinds.find((item) => item === select.value);
    if (!kind || kind === question.kind) return;
    const updated = changeKind(question, kind);
    if (losesAnswers(question, updated)) {
      select.value = question.kind;
      next = updated;
      confirmation.open();
    } else question = updated;
  }
  const invalid = $derived(question.maxPoints <= 0 || question.maxPoints > 10000);
</script>

<header>
  <label
    ><span>Тип вопроса</span>
    <select aria-label="Тип вопроса" {disabled} value={question.kind} onchange={(e) => updateKind(e.currentTarget)}>
      {#each kinds as item}<option value={item}>{questionKinds[item]}</option>{/each}
    </select>
  </label>
  <label class="score"
    ><span class="long">Максимальный балл</span><span class="short">Балл</span><input
      aria-label="Максимальный балл"
      type="number"
      step="any"
      min="0"
      max="10000"
      value={question.maxPoints}
      aria-invalid={invalid}
      aria-describedby={invalid ? "score-error" : undefined}
      onfocus={(e) => e.currentTarget.select()}
      oninput={(event) => (question.maxPoints = event.currentTarget.valueAsNumber || 0)}
    />
    {#if invalid}<small id="score-error" class="field-error">Больше 0, до 10 000</small>{/if}
  </label>
  {#if managed}
    <QuestionTimer
      bind:value={question.questionDurationSeconds}
      hint="Время идёт с открытия вопроса преподавателем. В «Структуре» можно изменить лимит для отдельной позиции."
    />
  {/if}
  <div class="actions">
    <button
      type="button"
      aria-label="Дублировать вопрос"
      title="Дублировать вопрос"
      onclick={duplicate}
      disabled={disabled || atLimit}><Icon data={Copy01Icon} size={20} /></button
    >
    <button type="button" aria-label="Удалить вопрос" title="Удалить вопрос" class="remove" onclick={remove} {disabled}
      ><Icon data={Delete02Icon} size={20} /></button
    >
  </div>
</header>

<Dialog bind:this={confirmation} label="Изменить тип вопроса?" onclose={() => (next = undefined)}>
  {#if next}
    {#if question.kind === "Classification" && next.kind === "Matching"}
      <p>
        В сопоставлении каждый вариант можно использовать только один раз. Для повторяющихся вариантов сохранится только
        первая пара. Остальные нужно выбрать заново.
      </p>
    {:else if next.kind === "Ordering"}
      <p>
        Правильным ответом станет текущий порядок вариантов. Прежние отметки и связи удалятся, а варианты будут
        перемешиваться при показе.
      </p>
    {:else}
      <p>
        При переходе на «{questionKinds[next.kind]}» несовместимые варианты и настройки проверки будут удалены. Текст
        вопроса сохранится.
      </p>
    {/if}
  {/if}
  {#snippet actions()}
    <button onclick={() => confirmation.close()}>Отмена</button>
    <button
      class="primary"
      onclick={() => {
        if (next) question = next;
        confirmation.close();
      }}>Изменить тип</button
    >
  {/snippet}
</Dialog>

<style>
  header,
  .actions,
  label {
    display: flex;
    align-items: center;
  }
  header {
    gap: 1.5rem;
    min-height: 4.75rem;
    padding-block: 0.75rem;
    white-space: nowrap;
    flex-wrap: wrap;
  }
  label {
    gap: 0.625rem;
  }
  select {
    width: 13.5rem;
  }
  .score {
    position: relative;
  }
  .score input {
    width: 6rem;
    text-align: center;
  }
  .score small {
    position: absolute;
    top: 100%;
    right: 0;
    font-size: 0.75rem;
  }
  .actions {
    margin-left: auto;
    gap: 0.25rem;
  }
  button[title] {
    width: 2.5rem;
    min-height: 2.5rem;
    padding: 0;
    border: 0;
    color: var(--muted);
  }
  button[title]:enabled:hover {
    color: var(--primary);
  }
  button.remove:enabled:hover {
    color: var(--danger);
    background: color-mix(in srgb, var(--danger) 6%, var(--surface));
  }
  .short {
    display: none;
  }
  @container (width < 76rem) {
    header {
      gap: 0.875rem;
    }
    label {
      gap: 0.375rem;
    }
    .long {
      display: none;
    }
    .short {
      display: inline;
    }
    select {
      width: 12.625rem;
    }
  }
  @container (width < 45rem) {
    header {
      gap: 0.5rem;
      min-height: 3.5rem;
      padding-block: 0.5rem;
    }
    .score input {
      width: 4.75rem;
    }
    .score:has(small) {
      margin-bottom: 1.125rem;
    }
  }
  @container (width < 30rem) {
    header :global(.timer) {
      order: 1;
    }
    header > label:first-child {
      flex: 1 1 100%;
      justify-content: space-between;
    }
    .score input {
      width: 6rem;
    }
  }
</style>
