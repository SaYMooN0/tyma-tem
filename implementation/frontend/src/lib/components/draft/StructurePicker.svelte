<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import QuestionTimer from "./QuestionTimer.svelte";
  import Dialog from "../Dialog.svelte";
  import Segmented from "../Segmented.svelte";
  import { questionCount } from "$lib/ts/list-view";
  import type { Question, TestContent } from "$lib/ts/backend/questions";
  import { matches, newQuestion, pointsLabel, questionKinds, questionLimit } from "./questions";
  import { assignedQuestions, matchesFilter, compose, type Group, type Slot } from "./structure";

  let {
    content,
    bank,
    apply
  }: { content: TestContent; bank: BankItem[]; apply: (structure: Slot[], extra: Question[], id: string) => void } =
    $props();
  const errorId = $props.id();
  let dialog: Dialog;
  let mode = $state("fixed");
  let source = $state("local");
  let method = $state("manual");
  let points = $state(1);
  let category = $state("");
  let manual = $state<string[]>([]);
  let edited = $state.raw<Group>();
  let opened = $state(false);
  let query = $state("");
  let amount = $state<number | undefined>(2);
  let duration = $state<number | null | undefined>();
  const managed = $derived(content.settings.navigation === "SharedAndControlled");
  const random = $derived(mode !== "fixed");
  const filter = $derived(random && method === "filter" ? { points, category: category || null } : undefined);
  const kind = $derived(random ? "Random" : "Fixed");
  const count = $derived(mode === "many" ? amount : 1);
  const fixed = $derived(
    new Set(
      content.structure
        .filter((slot) => slot.kind === "Fixed" && slot.slotId !== edited?.slot.slotId)
        .flatMap((s) => s.questionIds)
    )
  );
  const local = $derived(
    content.questions.map((question, index) => ({ id: question.questionId, question, index, source: "" }))
  );
  const external = $derived(
    bank.map(({ question, testName }, i) => ({ id: "bank-" + i, question, index: undefined, source: testName }))
  );
  const allRows = $derived([...local, ...external]);
  const scores = $derived(
    [...new Set((filter ? local : allRows).map((r) => r.question.maxPoints).filter((n) => n > 0 && n <= 10000))].sort(
      (a, b) => a - b
    )
  );
  const categories = $derived(
    [...new Set(local.flatMap((r) => (r.question.category?.trim() ? [r.question.category.trim()] : [])))].sort()
  );
  const selected = $derived(
    filter ? local.filter((r) => filter && matchesFilter(r.question, filter)).map((r) => r.id) : manual
  );
  const results = $derived(
    (filter || source === "local" ? local : external).filter(
      (row) =>
        (!random || row.question.maxPoints === points) &&
        (!filter || matchesFilter(row.question, filter)) &&
        matches(row.question, query, row.index, row.source)
    )
  );
  const copies = $derived(selected.filter((id) => id.startsWith("bank-")).length);
  const available = $derived(selected.filter((id) => !fixed.has(id)).length);
  const validCount = $derived(
    count !== undefined && Number.isInteger(count) && count >= (mode === "many" ? 2 : 1) && count <= questionLimit
  );
  const proposal = $derived(compose(content.structure, kind, selected, validCount && count ? count : 1, edited));
  const error = $derived.by(() => {
    if (duration != null && (duration < 0 || duration > 86400)) return "Проверьте время.";
    if (!validCount) return "Укажите от 2 до 100 вопросов.";
    if (!selected.length) return filter ? "По фильтру нет вопросов." : "";
    if (random && !(points > 0 && points <= 10000)) return "Задайте баллы в редакторе вопроса.";
    if (random && count && count > available) return "Доступно без повторов: " + available + ". Расширьте выбор.";
    if (copies + content.questions.length > questionLimit || proposal.next.length > questionLimit)
      return "В тесте может быть до 100 вопросов.";
    if (!assignedQuestions(proposal.next) && assignedQuestions(content.structure))
      return "Не хватает разных вопросов. Расширьте выбор.";
    return "";
  });
  const selectedSet = $derived(new Set(selected));
  const selectable = $derived(results.filter((row) => !fixed.has(row.id)));
  const all = $derived(selectable.length > 0 && selectable.every((row) => selectedSet.has(row.id)));
  function resetSelection() {
    manual = [];
    query = "";
    category = "";
    source = content.questions.length ? "local" : "bank";
  }
  export function open(current?: Group) {
    edited = current;
    resetSelection();
    mode = current?.slot.kind === "Random" ? (current.slots.length > 1 ? "many" : "one") : "fixed";
    method = current?.slot.filter ? "filter" : "manual";
    category = current?.slot.filter?.category ?? "";
    const ids = current?.slot.questionIds ?? [];
    points =
      current?.slot.filter?.points ??
      local.find((r) => ids.includes(r.id))?.question.maxPoints ??
      local[0]?.question.maxPoints ??
      scores[0] ??
      1;
    manual = local
      .filter((r) => ids.includes(r.id) && (mode === "fixed" || r.question.maxPoints === points))
      .map((r) => r.id);
    amount = current && current.slots.length > 1 ? current.slots.length : 2;
    duration = current?.slot.questionDurationSeconds;
    opened = true;
    dialog.open();
  }
  function toggleAll() {
    const ids = selectable.map((row) => row.id);
    manual = all ? manual.filter((id) => !ids.includes(id)) : [...new Set([...manual, ...ids])];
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
    for (const slot of created) {
      slot.filter = filter;
      slot.questionDurationSeconds = duration;
    }
    dialog.close();
    apply(next, extra, created[0].slotId);
  }
</script>

<Dialog
  bind:this={dialog}
  label={edited ? "Изменить место" : "Добавить место"}
  width="51rem"
  onclose={() => (opened = false)}
>
  {#if opened}
    <div class="picker">
      <div class="modes">
        {#each [["fixed", "Конкретный вопрос", "Всегда один и тот же"], ["one", "Случайный вопрос", "Один из подходящих"], ["many", "Список случайных", "Несколько без повторов"]] as item}
          <button
            aria-pressed={mode === item[0]}
            onclick={() => {
              if ((mode === "fixed") !== (item[0] === "fixed")) resetSelection();
              mode = item[0];
            }}>{item[1]}<small>{item[2]}</small></button
          >
        {/each}
      </div>
      {#if random}
        <div class="filters">
          <Segmented
            label="Выбор кандидатов"
            options={[
              { value: "manual", label: "Вручную" },
              { value: "filter", label: "По фильтру" }
            ]}
            bind:value={
              () => method,
              (value) => {
                method = value;
                query = "";
                if (value === "filter" && !local.some((r) => r.question.maxPoints === points)) {
                  points = local[0]?.question.maxPoints ?? 1;
                  manual = [];
                }
              }
            }
          />
          {#if mode === "many"}<label>Количество<input type="number" min="2" max="100" bind:value={amount} /></label
            >{/if}
          <label
            >За каждый<select
              bind:value={
                () => points,
                (value) => {
                  points = value;
                  manual = [];
                }
              }
            >
              {#each scores.includes(points) ? scores : [points, ...scores] as n}<option value={n}
                  >{pointsLabel(n)}</option
                >{/each}
            </select></label
          >
          {#if filter}
            <label
              >Категория<select bind:value={category}
                ><option value="">Все категории</option>
                {#each category && !categories.includes(category) ? [category, ...categories] : categories as name}<option
                    >{name}</option
                  >{/each}</select
              ></label
            >
          {/if}
        </div>
      {/if}
      {#if filter}
        <small>Список обновляется при изменении вопросов в тесте. Уже закреплённые вопросы пропускаются.</small>
      {:else}
        <div class="search">
          <Segmented
            label="Источник вопросов"
            options={[
              { value: "local", label: "В этом тесте" },
              { value: "bank", label: "Из банка" }
            ]}
            bind:value={
              () => source,
              (value) => {
                source = value;
                query = "";
              }
            }
          />
          <input bind:value={query} type="search" aria-label="Найти вопрос" placeholder="Номер, текст или категория" />
        </div>
      {/if}
      <div class="summary">
        <strong>{random ? "Доступно без повторов: " + available : "Выберите один вопрос"}</strong>
        {#if random && !filter}
          <button disabled={!selectable.length} onclick={toggleAll}>{all ? "Снять выделение" : "Выбрать все"}</button>
          {#if manual.length}<button onclick={() => (manual = [])}>Очистить</button>{/if}
        {/if}
        {#if random && validCount && count}<strong class="total"
            >{count} × {points} = {pointsLabel(count * points)}</strong
          >{/if}
      </div>
      <div class="results">
        {#each results as row (row.id)}
          {@const used = fixed.has(row.id)}
          <label class="item">
            <input
              type={random ? "checkbox" : "radio"}
              name="picked"
              checked={selectedSet.has(row.id) && !used}
              disabled={!!filter || used}
              onchange={(e) =>
                (manual = !random
                  ? [row.id]
                  : e.currentTarget.checked
                    ? [...manual, row.id]
                    : manual.filter((id) => id !== row.id))}
            />
            <span
              >{row.index === undefined ? "" : row.index + 1 + ". "}{row.question.content || "Без текста"}
              <small
                >{row.source ? row.source + " · " : ""}{row.question.category
                  ? row.question.category + " · "
                  : ""}{questionKinds[row.question.kind]} · {pointsLabel(row.question.maxPoints)}</small
              >
            </span>
            {#if used}<small>Закреплён</small>{/if}
          </label>
        {:else}<p class="quiet">Нет подходящих вопросов. Измените выбор или добавьте вопросы в тест.</p>{/each}
      </div>
      <div class="timing">
        <QuestionTimer
          label={random ? "Время на каждый вопрос" : "Ограничить время"}
          disabledValue={0}
          bind:value={() => duration ?? 0, (v) => (duration = v)}
          hint="Лимит действует только на этом месте."
        />
        {#if managed}
          {#if duration == null}<small>Действуют таймеры вопросов.</small>{:else}<button
              onclick={() => (duration = null)}>Вернуть таймеры вопросов</button
            >{/if}
          {#if duration == null}<button onclick={() => (duration = 0)}>Без лимита</button>{/if}
        {/if}
      </div>
    </div>
  {/if}
  {#snippet actions()}
    <div class="actions">
      {#if error}<small id={errorId} role="alert" class="field-error">{error}</small>
      {:else if copies}<small>В этот тест добавим {questionCount(copies)} из банка.</small>{/if}
      <button onclick={() => dialog.close()}>Отмена</button>
      <button class="primary" disabled={!selected.length || !!error} onclick={save}
        >{edited ? "Применить" : "Добавить место"}</button
      >
    </div>
  {/snippet}
</Dialog>

<style>
  .modes {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 0.5rem;
  }
  .modes button {
    display: grid;
    justify-items: start;
    text-align: left;
    gap: 0.25rem;
    padding: 0.875rem;
    font-size: 0.94rem;
    white-space: normal;
  }
  .modes button[aria-pressed="true"] {
    color: var(--primary);
    background: var(--primary-tint);
    border-color: var(--primary);
  }
  .filters,
  .timing {
    display: flex;
    align-items: center;
    gap: 0.625rem;
    flex-wrap: wrap;
  }
  .filters {
    align-items: end;
  }
  .filters label {
    display: grid;
    gap: 0.25rem;
    font-size: 0.8125rem;
    max-width: 13rem;
  }
  .filters input {
    width: 6rem;
  }
  .total {
    margin-left: auto;
    color: var(--primary);
  }
  .timing button {
    font-size: 0.8125rem;
    min-height: 2rem;
  }
  @media (width<40rem) {
    .modes button {
      padding: 0.5rem;
      font-size: 0.8125rem;
    }
    .modes small {
      display: none;
    }
  }

  .picker {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.875rem;
  }
  .actions,
  .search,
  .summary,
  .item {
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
  .summary button {
    border: 0;
    min-height: 2rem;
    padding: 0.25rem 0.5rem;
  }
  .results {
    height: clamp(9rem, 30dvh, 21rem);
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
  .item:has(:disabled:not(:checked)) {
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
    .actions small {
      width: 100%;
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
