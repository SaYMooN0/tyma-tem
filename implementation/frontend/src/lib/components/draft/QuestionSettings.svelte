<script lang="ts">
  import { kinds, type Question } from "$lib/ts/backend/questions";
  import { Copy01Icon, Delete02Icon } from "$lib/icons/ui";
  import Dialog from "../Dialog.svelte";
  import Icon from "../Icon.svelte";
  import QuestionTimer from "./QuestionTimer.svelte";
  import { changeKind, losesAnswers, questionKinds } from "./questions";

  interface Props {
    question: Question;
    categories: string[];
    managed: boolean;
    duplicate: () => void;
    disabled: boolean;
    atLimit: boolean;
    remove: () => void;
  }
  let { categories, question = $bindable(), managed, remove, duplicate, disabled, atLimit }: Props = $props();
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
  const listId = $props.id();
  const invalid = $derived(question.maxPoints <= 0 || question.maxPoints > 10000);
</script>

<header>
  <label
    ><span>Тип вопроса</span>
    <select aria-label="Тип вопроса" {disabled} value={question.kind} onchange={(e) => updateKind(e.currentTarget)}>
      {#each kinds as item}<option value={item}>{questionKinds[item]}</option>{/each}
    </select>
  </label>
  <label class="category">
    <span>Категория</span>
    <input
      list={listId}
      placeholder="Выбрать или создать"
      maxlength="100"
      value={question.category ?? ""}
      oninput={(e) => (question.category = e.currentTarget.value || null)}
      onchange={(e) => (question.category = e.currentTarget.value.trim() || null)}
    />
  </label>
  <datalist id={listId}
    >{#each categories as name}<option value={name}></option>{/each}</datalist
  >
  <label class="score"
    ><span>Баллы</span>
    <input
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
  .actions {
    display: flex;
    align-items: center;
    gap: 0.875rem;
  }
  header {
    flex-wrap: wrap;
    padding: 1rem 0;
  }
  label {
    display: grid;
    gap: 0.35rem;
    font-size: 0.8125rem;
    color: var(--muted);
    font-weight: 550;
    min-width: 0;
  }
  label:first-child {
    width: 14rem;
  }
  .category {
    flex: 1 1 12rem;
    max-width: 19rem;
  }
  input,
  select {
    width: 100%;
    font-size: 0.9375rem;
    font-weight: 500;
    color: var(--text);
  }
  .score {
    width: 6rem;
  }
  .score input {
    text-align: center;
    font-weight: 650;
    color: var(--primary);
    background: var(--primary-tint);
  }
  .score small {
    font-size: 0.75rem;
  }
  .actions {
    margin-left: auto;
    gap: 0.25rem;
    align-self: end;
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
  }
  @container (width<41rem) {
    header {
      gap: 0.5rem;
      padding: 0.625rem 0;
    }
    label:first-child {
      flex: 1 1 60%;
    }
    .score {
      width: 5rem;
      order: 1;
    }
    .category {
      order: 2;
      max-width: none;
      flex: 1 1 55%;
    }
    .actions {
      order: 3;
    }
    header :global(.timer) {
      order: 4;
      flex-basis: 100%;
    }
  }
</style>
