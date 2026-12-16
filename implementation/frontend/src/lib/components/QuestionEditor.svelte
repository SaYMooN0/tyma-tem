<script lang="ts">
  import { tick } from "svelte";
  import Switch from "./Switch.svelte";
  import Segmented from "./Segmented.svelte";
  import { blankChoice as blank, choiceLimit } from "./draft/questions";
  import type { Question } from "../ts/backend/questions";
  import ChoiceField from "./draft/ChoiceField.svelte";
  import Icon from "./Icon.svelte";
  import { ArrowDown01Icon, ArrowUp01Icon, Delete02Icon, Add01Icon } from "../icons/ui";
  let {
    question = $bindable(),
    token,
    upload
  }: { question: Question; token: string; upload: (delta: number) => void } = $props();
  let list = $state<HTMLElement>();
  const classification = $derived(question.kind === "Classification");
  const matching = $derived(question.kind === "Matching");
  const multiple = $derived(question.kind === "MultipleChoice");
  const instruction = $derived(
    multiple
      ? "Отметьте все правильные ответы"
      : question.kind === "SingleChoice"
        ? "Отметьте правильный ответ"
        : question.kind === "Ordering"
          ? "Расставьте варианты в правильном порядке"
          : classification
            ? "Назовите категории и распределите элементы"
            : "Свяжите каждый элемент с одним вариантом"
  );
  async function focusLast(selector: string) {
    await tick();
    const row = list?.querySelector<HTMLElement>(selector);
    row?.querySelector<HTMLInputElement>("input[type=text],input:not([type])")?.focus({ preventScroll: true });
    row?.scrollIntoView({ block: "nearest" });
  }
  let groupField: "categories" | "choices" = $derived(question.kind === "Classification" ? "categories" : "choices");
  const itemList = $derived(question.items ?? []);
  let choiceList = $derived(question[groupField] ?? []);
  let selected = $derived(Array.isArray(question.expectedAnswer) ? question.expectedAnswer : []);
  let assignments = $derived(
    question.expectedAnswer && typeof question.expectedAnswer === "object" && !Array.isArray(question.expectedAnswer)
      ? question.expectedAnswer
      : {}
  );

  function removeChoice(id: string) {
    question[groupField] = choiceList.filter((option) => option.id !== id);
    if (question.expectedAnswer === id) question.expectedAnswer = null;
    if (Array.isArray(question.expectedAnswer)) {
      question.expectedAnswer = question.expectedAnswer.filter((value) => value !== id);
    }
    if (Object.values(assignments).includes(id)) {
      question.expectedAnswer = Object.fromEntries(Object.entries(assignments).filter(([, value]) => value !== id));
    }
  }

  function toggle(id: string, checked: boolean) {
    question.expectedAnswer = checked ? [...selected, id] : selected.filter((value) => value !== id);
  }

  function removeItem(id: string) {
    question.items = (question.items ?? []).filter((item) => item.id !== id);
    question.expectedAnswer = Object.fromEntries(Object.entries(assignments).filter(([key]) => key !== id));
  }

  function moveChoice(index: number, direction: number) {
    const next = [...choiceList];
    const other = index + direction;
    [next[index], next[other]] = [next[other], next[index]];
    question.choices = next;
    question.expectedAnswer = next.map((option) => option.id);
  }

  function addChoice() {
    question[groupField] = [...choiceList, blank()];
    void focusLast(".choices > :last-child");
    if (question.kind === "Ordering") {
      question.expectedAnswer = (question.choices ?? []).map((option) => option.id);
    }
  }
</script>

{#if question.kind === "FreeInput"}
  <section class="stack" data-grading>
    <h3>Проверка ответа</h3>
    <div>
      <Segmented
        label="Проверка"
        options={[
          { value: "Manual", label: "Вручную" },
          { value: "Regex", label: "По регулярному выражению" }
        ]}
        bind:value={
          () => (question.gradingRule?.mode === "Regex" ? "Regex" : "Manual"),
          (mode) => (question.gradingRule = { mode: mode === "Regex" ? "Regex" : "Manual" })
        }
      />
    </div>
    {#if question.gradingRule?.mode === "Regex"}
      <label
        >Регулярное выражение<input
          type="text"
          value={question.gradingRule.pattern ?? ""}
          oninput={(e) => (question.gradingRule = { mode: "Regex", pattern: e.currentTarget.value })}
        /></label
      >
    {/if}
  </section>
{:else}
  <section class="answers" bind:this={list}>
    <div class="spread">
      <h3>{classification ? "Категории" : question.kind === "Ordering" ? "Правильный порядок" : "Варианты ответа"}</h3>
      <Switch
        stable
        label="Перемешивать варианты"
        bind:checked={
          () => question.answerOrder === "Random", (enabled) => (question.answerOrder = enabled ? "Random" : "Preserve")
        }
      />
    </div>
    <p class="quiet">{instruction}</p>
    <div class="choices">
      {#each choiceList as option, index (option.id)}
        <div class="option">
          {#if question.kind === "SingleChoice"}
            <input
              aria-label={`Правильный вариант ${index + 1}`}
              type="radio"
              name={"correct-" + question.questionId}
              checked={question.expectedAnswer === option.id}
              onchange={() => (question.expectedAnswer = option.id)}
            />
          {:else if question.kind === "MultipleChoice"}
            <input
              aria-label={`Правильный вариант ${index + 1}`}
              type="checkbox"
              checked={selected.includes(option.id)}
              onchange={(event) => toggle(option.id, event.currentTarget.checked)}
            />
          {:else}<span class="number">{index + 1}.</span>{/if}
          <ChoiceField
            bind:option={choiceList[index]}
            {token}
            {upload}
            label={(question.kind === "Classification" ? "Категория " : "Вариант ") + (index + 1)}
          />
          {#if question.kind === "Ordering"}
            <button
              type="button"
              disabled={index === 0}
              title="Поднять вариант"
              class="icon"
              aria-label="Вверх"
              onclick={() => moveChoice(index, -1)}><Icon data={ArrowUp01Icon} /></button
            >
            <button
              type="button"
              disabled={index + 1 === choiceList.length}
              title="Опустить вариант"
              class="icon"
              aria-label="Вниз"
              onclick={() => moveChoice(index, 1)}><Icon data={ArrowDown01Icon} /></button
            >
          {/if}
          <button
            type="button"
            aria-label={`Удалить вариант ${index + 1}`}
            class="icon delete"
            title="Удалить вариант"
            onclick={() => removeChoice(option.id)}><Icon data={Delete02Icon} /></button
          >
        </div>
      {/each}
    </div>
    <div>
      <button type="button" disabled={choiceList.length >= choiceLimit} onclick={addChoice}>
        <Icon data={Add01Icon} />{classification ? "Добавить категорию" : "Добавить вариант"}</button
      >
    </div>
    {#if multiple}
      <div class="spread" data-grading>
        <h3>Начисление баллов</h3>
        <Segmented
          label="Начисление баллов"
          options={[
            { value: "FullOrZero", label: "Всё или ноль" },
            { value: "Proportional", label: "Пропорционально" }
          ]}
          bind:value={
            () => (question.gradingRule?.mode === "Proportional" ? "Proportional" : "FullOrZero"),
            (mode) => (question.gradingRule = { mode: mode === "Proportional" ? "Proportional" : "FullOrZero" })
          }
        />
      </div>
    {/if}
    {#if matching || classification}
      <h3>Элементы</h3>
      <div class="items">
        {#each question.items ?? [] as item, index (item.id)}
          <div class="option assignment">
            <ChoiceField bind:option={itemList[index]} {token} {upload} label={"Элемент " + (index + 1)} />
            <select
              aria-label={(classification ? "Категория" : "Правильный вариант") + " для элемента " + (index + 1)}
              value={assignments[item.id] ?? ""}
              onchange={(event) => {
                const { [item.id]: previous, ...rest } = assignments;
                const selectedId = event.currentTarget.value;
                question.expectedAnswer = selectedId ? { ...rest, [item.id]: selectedId } : rest;
              }}
            >
              <option value="">{classification ? "Категория" : "Правильный вариант"}</option>
              {#each choiceList as option, i (option.id)}<option
                  value={option.id}
                  disabled={matching &&
                    assignments[item.id] !== option.id &&
                    Object.values(assignments).includes(option.id)}>{i + 1}. {option.text}</option
                >{/each}
            </select>
            <button
              type="button"
              class="icon delete"
              title="Удалить элемент"
              aria-label={"Удалить элемент " + (index + 1)}
              onclick={() => removeItem(item.id)}><Icon data={Delete02Icon} /></button
            >
          </div>
        {/each}
      </div>
      <div>
        <button
          type="button"
          disabled={itemList.length >= choiceLimit}
          onclick={() => {
            question.items = [...itemList, blank()];
            void focusLast(".items > :last-child");
          }}><Icon data={Add01Icon} />Добавить элемент</button
        >
      </div>
    {/if}
  </section>
{/if}

<style>
  .answers,
  .choices,
  .items {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.75rem;
  }
  .answers > p {
    margin-top: -0.5rem;
  }
  .option {
    display: flex;
    align-items: start;
    gap: 0.5rem;
    scroll-margin: 0.75rem;
  }
  .number,
  input {
    margin-top: 0.75rem;
  }
  .number {
    min-width: 1.375rem;
    font-size: 0.875rem;
    text-align: right;
  }
  .icon {
    padding: 0.375rem;
    border: 0;
    color: var(--muted);
    flex: none;
    min-height: 2.5rem;
  }
  .option > input {
    cursor: pointer;
  }
  .delete:hover {
    color: var(--danger);
  }
  h3 {
    font-weight: 600;
  }
  .assignment select {
    width: min(35%, 15rem);
    font-size: 0.875rem;
  }
  @container (width < 22rem) {
    [data-grading] :global(.segments span) {
      padding-inline: 0.375rem;
      overflow-wrap: anywhere;
    }
  }
  @container (width < 31rem) {
    .assignment {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto;
    }
    .assignment select {
      grid-row: 2;
      width: 100%;
    }
    .option:not(.assignment) {
      gap: 0.25rem;
    }
    .icon {
      padding: 0.125rem;
    }
  }
</style>
