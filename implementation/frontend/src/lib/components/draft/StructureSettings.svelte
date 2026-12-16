<script lang="ts">
  import { tick } from "svelte";
  import { ArrowUp01Icon, ArrowDown01Icon, Delete02Icon, Edit02Icon } from "$lib/icons/ui";
  import { timeLimit } from "$lib/ts/list-view";
  import Icon from "../Icon.svelte";
  import QuestionTimer from "./QuestionTimer.svelte";
  import { pointsLabel, questionLimit } from "./questions";
  import { positionLabel, type Group, type Slot, type settings } from "./structure";

  type Row = Group & ReturnType<typeof settings>;
  let {
    row,
    groups,
    index,
    managed,
    capacity,
    move,
    remove,
    pick,
    edit,
    update,
    resize
  }: {
    row: Row;
    groups: Group[];
    index: number;
    managed: boolean;
    capacity: number;
    move: (index: number) => void;
    remove: () => void;
    pick: () => void;
    edit: (id: string) => void;
    update: (values: Partial<Pick<Slot, "maxPoints" | "questionDurationSeconds">>) => void;
    resize: (count: number) => boolean;
  } = $props();

  const random = $derived(row.slot.kind === "Random");
  const count = $derived(row.slots.length);
  const max = $derived(Math.min(row.available.length, capacity + count, questionLimit));
  let amount = $derived(count);
  let countError = $state("");
  let scoreInput = $state<HTMLInputElement>();
  let reset = $state(0);
  let container: HTMLElement;

  export async function focusIssue(path: string) {
    await tick();
    const target =
      path.endsWith("maxPoints") && row.members.length
        ? scoreInput
        : path.endsWith("questionDurationSeconds")
          ? (container.querySelector<HTMLElement>(".timer input") ??
            container.querySelector<HTMLElement>(".timer button"))
          : container.querySelector<HTMLElement>(".pick");
    target?.focus();
  }

  function changeCount(value: number) {
    amount = value;
    if (!Number.isInteger(value) || value < 1 || value > max) countError = "Укажите от 1 до " + max + ".";
    else if (!resize(value)) countError = "Для такого количества не хватает разных вопросов.";
    else countError = "";
  }
  function changeTime(value?: number | null) {
    update({ questionDurationSeconds: value });
  }
</script>

<aside bind:this={container} aria-label="Настройки позиции">
  <div class="spread">
    <h2>{random ? "Случайная группа" : "Вопрос"} {positionLabel(row)}</h2>
    <div class="controls">
      <button title="Переместить выше" aria-label="Переместить выше" disabled={!index} onclick={() => move(index - 1)}
        ><Icon data={ArrowUp01Icon} /></button
      >
      <button
        title="Переместить ниже"
        aria-label="Переместить ниже"
        disabled={index === groups.length - 1}
        onclick={() => move(index + 1)}><Icon data={ArrowDown01Icon} /></button
      >
      <button title="Убрать из структуры" aria-label="Убрать из структуры" class="remove" onclick={remove}
        ><Icon data={Delete02Icon} /></button
      >
    </div>
  </div>
  {#if !row.members.length}
    <p>{random ? "В группе нет вопросов" : "Вопрос не выбран"}</p>
    <div><button class="pick primary" onclick={pick}>{random ? "Выбрать вопросы" : "Выбрать вопрос"}</button></div>
  {:else}
    {#if !random}
      <p>{row.members[0]?.content || "Без текста"}</p>
      <div class="line">
        <button class="pick" onclick={pick}>Заменить вопрос</button>
        {#if row.members.length}<button onclick={() => edit(row.members[0].questionId)}
            ><Icon data={Edit02Icon} size={17} />Редактировать</button
          >{/if}
      </div>
    {/if}
    <section>
      {#if random}
        <div>
          <label
            >Выдать случайно
            <input
              type="number"
              min="1"
              {max}
              aria-invalid={!!countError}
              value={Number.isNaN(amount) ? "" : amount}
              onfocus={(e) => e.currentTarget.select()}
              oninput={(e) => changeCount(e.currentTarget.valueAsNumber)}
              onblur={() => {
                amount = count;
                countError = "";
              }}
            />
            <small>из {row.available.length}</small>
          </label>
          {#if countError}<small class="field-error" role="alert">{countError}</small>{/if}
        </div>
      {/if}
      <div>
        <label
          >{random ? "Балл за каждый вопрос" : "Максимальный балл"}
          <input
            bind:this={scoreInput}
            type="number"
            step="any"
            min="0"
            max="10000"
            value={row.score ?? ""}
            placeholder={row.score === undefined ? "Разный" : undefined}
            aria-invalid={row.score !== undefined && (row.score <= 0 || row.score > 10000)}
            onfocus={(e) => e.currentTarget.select()}
            oninput={(e) => update({ maxPoints: e.currentTarget.valueAsNumber || 0 })}
          />
        </label>
        {#if row.score !== undefined && (row.score <= 0 || row.score > 10000)}
          <small class="field-error">Укажите балл больше 0 и до 10 000.</small>
        {/if}
        {#if row.slot.maxPoints != null}
          <button class="reset" onclick={() => update({ maxPoints: null })}
            >Вернуть {row.points !== undefined ? pointsLabel(row.points) : "баллы из вопросов"}</button
          >
        {:else if row.points === undefined}
          <small>Сейчас у каждого вопроса свой балл. Укажите значение, чтобы задать одинаковый для всех.</small>
        {/if}
      </div>
      <div>
        {#key reset}
          <QuestionTimer
            label={random ? "Ограничить время на каждый вопрос" : "Ограничить время"}
            disabledValue={0}
            inherited={row.slot.questionDurationSeconds == null}
            bind:value={() => row.time, changeTime}
            hint={managed
              ? "Время идёт с открытия вопроса преподавателем. Пауза останавливает отсчёт."
              : "Отсчёт начинается при первом открытии вопроса. Время продолжает идти, даже если студент перешёл к другому вопросу."}
          />
        {/key}
        {#if row.slot.questionDurationSeconds != null && managed}
          <button
            class="reset"
            onclick={() => {
              changeTime(null);
              reset++;
            }}>Вернуть время из {random ? "вопросов" : "вопроса"}</button
          >
        {:else if row.time === undefined}
          <small>В группе действуют разные ограничения времени.</small>
          <button class="reset" onclick={() => changeTime(0)}>Снять все ограничения времени в группе</button>
        {/if}
      </div>
      {#if groups.length > 1}
        <label
          >Позиция в списке
          <select value={index} onchange={(event) => move(Number(event.currentTarget.value))}>
            {#each groups as group, i (group.slot.slotId)}
              <option value={i}>{i + 1}</option>
            {/each}
          </select>
        </label>
      {/if}
    </section>
    {#if random}
      <section>
        <div class="spread">
          <h3>Состав группы</h3>
          <button class="pick" onclick={pick}>Изменить состав</button>
        </div>
        <ul>
          {#each row.members as question (question.questionId)}
            <li>
              <button type="button" class="edit" title="Открыть в редакторе" onclick={() => edit(question.questionId)}>
                <span>{question.content || "Без текста"}</span><Icon data={Edit02Icon} size={17} />
              </button>
              {#if !row.available.includes(question)}
                <small>Выдаётся отдельно и пропускается в группе</small>
              {:else if row.score === undefined || row.time === undefined}
                <small
                  >{pointsLabel(row.score ?? question.maxPoints)} · {timeLimit(
                    row.time ?? question.questionDurationSeconds
                  )}</small
                >
              {/if}
            </li>
          {/each}
        </ul>
      </section>
    {/if}
  {/if}
</aside>

<style>
  aside {
    display: flex;
    flex-direction: column;
    gap: 1rem;
    min-width: 0;
    min-height: 0;
    container-type: inline-size;
    overflow: auto;
    scrollbar-width: thin;
    padding: 1.25rem 0.5rem 1.5rem 1.25rem;
    border-left: 1px solid var(--border);
  }
  aside > .spread {
    flex-wrap: nowrap;
  }
  .line {
    gap: 0.5rem;
  }
  .pick,
  .line button {
    min-height: 2.5rem;
  }
  .controls,
  label {
    display: flex;
    align-items: center;
    gap: 0.25rem;
  }
  .controls button {
    width: 2.5rem;
    min-height: 2.5rem;
    border: 0;
    padding: 0;
    color: var(--muted);
  }
  .controls .remove:enabled:hover {
    color: var(--danger);
  }
  section {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 1rem;
    border-top: 1px solid var(--border);
    padding-top: 1.25rem;
    margin-top: 0.25rem;
  }
  label {
    flex-wrap: wrap;
    gap: 0.5rem;
    font-size: 1rem;
    font-weight: 450;
  }
  label input,
  label select {
    width: 6.75rem;
    padding-inline: 0.5rem;
    margin-left: auto;
    text-align: center;
  }
  button.reset {
    display: flex;
    border: none;
    min-height: 1.875rem;
    padding: 0.25rem 0;
    font-weight: 500;
  }
  p,
  li {
    overflow-wrap: anywhere;
  }
  p {
    max-height: 5lh;
    flex: none;
    overflow: auto;
  }
  ul {
    padding: 0;
    margin: 0;
    list-style: none;
  }
  li + li {
    border-top: 1px solid var(--border);
  }
  button.edit {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    align-items: center;
    width: 100%;
    padding: 0.75rem 0.5rem;
    border: 0;
    text-align: left;
    color: var(--text);
    font-size: 0.9375rem;
    font-weight: 450;
    gap: 1rem;
  }
  button.edit :global(svg) {
    color: var(--primary);
  }
  li small {
    padding-left: 0.5rem;
  }
  @container (width < 21rem) {
    .pick,
    .line button {
      padding-inline: 0.5rem;
    }
  }
  @container (width < 19rem) {
    .line button {
      flex: 1 1 auto;
      padding-inline: 0.25rem;
    }
  }
  @container structure (width < 45rem) {
    aside {
      grid-column: 1 / -1;
      min-height: 19rem;
      padding: 0.75rem 0;
      border-top: 1px solid var(--border);
      border-left: none;
    }
  }
</style>
