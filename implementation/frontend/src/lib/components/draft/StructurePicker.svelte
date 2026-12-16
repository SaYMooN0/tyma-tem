<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import { tick } from "svelte";
  import Dialog from "../Dialog.svelte";
  import Segmented from "../Segmented.svelte";
  import { questionCount } from "$lib/ts/list-view";
  import type { Question, TestContent } from "$lib/ts/backend/questions";
  import { matches, newQuestion, pointsLabel, questionKinds, questionLimit } from "./questions";
  import { assignedQuestions, compose, type Group, type Slot } from "./structure";

  let {
    content,
    bank,
    apply
  }: { content: TestContent; bank: BankItem[]; apply: (structure: Slot[], extra: Question[], id: string) => void } =
    $props();
  const errorId = $props.id();
  let dialog: Dialog;
  let search = $state<HTMLInputElement>();
  let kind = $state<Slot["kind"]>("Fixed");
  let source = $state("local");
  let selected = $state<string[]>([]);
  let edited = $state.raw<Group>();
  let opened = $state(false);
  let query = $state("");
  let count = $state<number | undefined>(1);
  const random = $derived(kind === "Random");
  const replace = $derived(!!edited && !random);
  const label = $derived(
    random
      ? edited
        ? "Изменить состав группы"
        : "Случайная группа"
      : replace
        ? edited?.slot.questionIds.length
          ? "Заменить вопрос"
          : "Выбрать вопрос"
        : "Добавить вопросы"
  );
  const fixed = $derived(
    new Set(
      content.structure
        .filter((s) => s.kind === "Fixed" && s.slotId !== edited?.slot.slotId)
        .flatMap((s) => s.questionIds)
    )
  );
  const pools = $derived(
    new Set(
      content.structure
        .filter((s) => s.kind === "Random" && !edited?.slots.some((old) => old.slotId === s.slotId))
        .flatMap((s) => s.questionIds)
    )
  );
  const local = $derived(
    content.questions.map((question, index) => ({ id: question.questionId, question, index, source: "" }))
  );
  const external = $derived(
    bank.map(({ question, testName }, i) => ({ id: "bank-" + i, question, index: undefined, source: testName }))
  );
  const results = $derived(
    (source === "local" ? local : external).filter((row) => matches(row.question, query, row.index, row.source))
  );
  const copies = $derived(selected.filter((id) => id.startsWith("bank-")).length);
  const excluded = $derived(
    random ? selected.filter((id) => fixed.has(id) && edited?.slot.questionIds.includes(id)).length : 0
  );
  const validCount = $derived(
    count !== undefined &&
      Number.isInteger(count) &&
      count >= 1 &&
      count <= Math.min(questionLimit, selected.length - excluded)
  );
  const proposal = $derived(compose(content.structure, kind, selected, validCount && count ? count : 1, edited));
  const error = $derived.by(() => {
    if (!selected.length) return "";
    if (random && !validCount)
      return selected.length === excluded
        ? "Все выбранные вопросы выдаются отдельно."
        : "Укажите от 1 до " + Math.min(selected.length - excluded, questionLimit) + " вопросов.";
    if (copies + content.questions.length > questionLimit)
      return "В тесте может быть не больше " + questionLimit + " вопросов.";
    if (proposal.next.length > questionLimit) return "В варианте может быть не больше " + questionLimit + " вопросов.";
    if (!assignedQuestions(proposal.next) && assignedQuestions(content.structure))
      return "Вопросы пересекаются. Уменьшите количество или расширьте выбор, чтобы выдавать без повторов.";
    return "";
  });
  const selectedSet = $derived(new Set(selected));
  const selectable = $derived(results.filter((row) => !disabled(row.id)));
  const all = $derived(selectable.length > 0 && selectable.every((row) => selectedSet.has(row.id)));
  const shared = $derived(!random && selected.some((id) => pools.has(id)));

  export async function open(type: Slot["kind"], current?: Group) {
    edited = current;
    kind = type;
    source = content.questions.length ? "local" : "bank";
    query = "";
    selected = current?.slot.questionIds.filter((id) => content.questions.some((q) => q.questionId === id)) ?? [];
    count = current?.slots.length ?? 1;
    opened = true;
    dialog.open();
    await tick();
    search?.focus();
  }

  function disabled(id: string) {
    return (
      (!random && fixed.has(id)) ||
      (!selectedSet.has(id) &&
        id.startsWith("bank-") &&
        content.questions.length + (replace ? 0 : copies) >= questionLimit)
    );
  }
  function toggleAll() {
    const ids = selectable.map((item) => item.id);
    if (all) selected = selected.filter((id) => !ids.includes(id));
    else {
      const room = questionLimit - content.questions.length - copies;
      const add = ids.filter((id) => !selectedSet.has(id));
      selected = [...selected, ...(source === "bank" ? add.slice(0, room) : add)];
    }
  }
  function save() {
    if (!selected.length || error) return;
    const extra: Question[] = [];
    const ids = selected.map((id) => {
      if (!id.startsWith("bank-")) return id;
      const copy = newQuestion($state.snapshot(bank[Number(id.slice(5))].question));
      extra.push(copy);
      return copy.questionId;
    });
    const { next, created } = compose(content.structure, kind, ids, count ?? 1, edited);
    dialog.close();
    apply(next, extra, created[0].slotId);
  }
</script>

<Dialog bind:this={dialog} {label} width="56rem" onclose={() => (opened = false)}>
  {#if opened}
    <div class="picker">
      <div class="search">
        <Segmented
          label="Источник вопросов"
          options={[
            { value: "local", label: "В этом тесте" },
            { value: "bank", label: "Из банка" }
          ]}
          bind:value={
            () => source,
            (next) => {
              source = next;
              query = "";
            }
          }
        />
        <input
          bind:this={search}
          bind:value={query}
          type="search"
          aria-label="Найти вопрос"
          placeholder={source === "local" ? "Номер или текст вопроса" : "Вопрос или тест"}
        />
      </div>
      <div class="summary">
        <strong>{replace ? "Выберите один вопрос" : "Выбрано " + selected.length}</strong>
        {#if !replace}
          <button type="button" disabled={!selectable.length} onclick={toggleAll}
            >{all ? "Снять выделение" : "Выбрать все"}</button
          >
          {#if selected.length}<button onclick={() => (selected = [])}>Очистить</button>{/if}
        {/if}
        {#if random}
          <label
            >Выдать случайно <input
              type="number"
              min="1"
              max={selected.length - excluded || questionLimit}
              aria-invalid={!!selected.length && !validCount}
              aria-describedby={selected.length && !validCount ? errorId : undefined}
              bind:value={count}
              onfocus={(e) => e.currentTarget.select()}
            />
            из {selected.length - excluded}</label
          >
        {/if}
      </div>
      <div class="results">
        {#each results as row (row.id)}
          {@const used = fixed.has(row.id)}
          <label class="item">
            <input
              type={replace ? "radio" : "checkbox"}
              name="picked"
              checked={selectedSet.has(row.id)}
              disabled={disabled(row.id)}
              onchange={(e) =>
                (selected = replace
                  ? [row.id]
                  : e.currentTarget.checked
                    ? [...selected, row.id]
                    : selected.filter((id) => id !== row.id))}
            />
            <span>
              {row.index === undefined ? "" : row.index + 1 + ". "}{row.question.content || "Без текста"}
              <small
                >{row.source ? row.source + " · " : ""}{questionKinds[row.question.kind]} · {pointsLabel(
                  row.question.maxPoints
                )}</small
              >
            </span>
            {#if used}<small>{random ? "Отдельный вопрос" : "Уже в варианте"}</small>{:else if pools.has(row.id)}<small
                >В другой группе</small
              >{/if}
          </label>
        {:else}
          <p class="quiet">
            {query
              ? "Вопросы не найдены"
              : source === "bank"
                ? "Нет опубликованных вопросов."
                : "Создайте вопросы на вкладке «Вопросы» или добавьте их из банка."}
          </p>
        {/each}
      </div>
      {#if shared}
        <p class="quiet">
          Выбранные вопросы получит каждый студент. При случайном выборе из групп они будут пропущены, чтобы избежать
          повторов.
        </p>
      {:else if excluded}
        <p class="quiet">Часть вопросов выдаётся отдельно ({excluded}). В группе они будут пропущены.</p>
      {:else if source === "local" && !random && !replace && fixed.size === content.questions.length && fixed.size}
        <p class="quiet">Все вопросы уже добавлены. Чтобы объединить их, выберите «Случайная группа».</p>
      {:else if random}
        <p class="quiet">
          {proposal.removed.length
            ? "Группа заменит отдельные позиции (" + proposal.removed.length + "). Вопросы останутся в тесте."
            : "Студент получит вопросы без повторов. Баллы и время можно задать для всей группы."}
        </p>
      {/if}
    </div>
  {/if}
  {#snippet actions()}
    <div class="actions">
      {#if error}<small id={errorId} role="alert" class="field-error">{error}</small>
      {:else if copies}<small>В этот тест добавим {questionCount(copies)} из банка.</small>{/if}
      <button onclick={() => dialog.close()}>Отмена</button>
      <button class="primary" disabled={!selected.length || !!error} onclick={save}
        >{edited ? "Применить" : random ? "Собрать группу" : "Добавить в вариант"}</button
      >
    </div>
  {/snippet}
</Dialog>

<style>
  .picker {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.875rem;
  }
  .actions,
  .search,
  .summary,
  .item,
  .summary label {
    display: flex;
    align-items: center;
    gap: 0.75rem;
  }
  .actions {
    width: 100%;
    min-width: 0;
    justify-content: flex-end;
  }
  .actions,
  .search,
  .summary {
    flex-wrap: wrap;
  }
  .search input {
    flex: 1 1 16rem;
  }
  .summary {
    min-height: 2.5rem;
    font-size: 0.875rem;
  }
  .summary label {
    margin-left: auto;
  }
  .summary input {
    width: 5rem;
    text-align: center;
  }
  .summary button {
    border: 0;
    min-height: 2rem;
    padding: 0.25rem 0.5rem;
  }
  .results {
    height: min(40dvh, 30rem);
    overflow: auto;
    scrollbar-width: thin;
  }
  .item {
    padding: 0.75rem 0.875rem;
    gap: 1rem;
    border-bottom: 1px solid var(--border);
    font-size: 1rem;
    font-weight: 450;
    overflow-wrap: anywhere;
    cursor: pointer;
  }
  .item > span {
    min-width: 0;
  }
  .item:hover:has(:enabled:not(:checked)) {
    background: var(--editor-surface);
  }
  .item:has(:checked) {
    background: var(--primary-tint);
  }
  .item:has(:disabled) {
    color: var(--muted);
    cursor: default;
  }
  .item > small {
    flex: none;
    max-width: 35%;
    margin-left: auto;
    margin-right: 0;
  }
  small {
    display: block;
    font-weight: 400;
    margin-right: auto;
  }
  .item span small {
    margin-top: 0.25rem;
  }
  button {
    flex: none;
  }
  @media (width < 35rem) {
    .picker,
    .search,
    .summary,
    .actions {
      gap: 0.5rem;
    }
    .summary strong,
    .summary label,
    .actions small {
      width: 100%;
    }
    .summary label {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto max-content;
      gap: 0.5rem;
    }
    .summary button {
      padding-inline: 0.25rem;
    }
    .actions button {
      padding-inline: 0.25rem;
    }
    .item {
      display: grid;
      align-items: start;
      grid-template-columns: auto minmax(0, 1fr);
      gap: 0.25rem 0.75rem;
      padding: 0.75rem 0.5rem;
    }
    .item input {
      margin-top: 0.25rem;
    }
    .item > small {
      grid-column: 2;
      max-width: none;
      margin-left: 0;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .item {
      transition: background-color var(--motion-color);
    }
  }
</style>
