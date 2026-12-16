<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import { onMount, tick } from "svelte";
  import { toast } from "svelte-sonner";
  import type { Question, TestContent } from "$lib/ts/backend/questions";
  import { questionCount, timeLimit } from "$lib/ts/list-view";
  import { Add01Icon, Clock01Icon, DragDropVerticalIcon, Flowchart01Icon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import Switch from "../Switch.svelte";
  import SettingHint from "../SettingHint.svelte";
  import StructurePicker from "./StructurePicker.svelte";
  import StructureSettings from "./StructureSettings.svelte";
  import { assignedQuestions, groupsOf, moveGroup, positionLabel, settings, totalScore, type Slot } from "./structure";
  import { pointsLabel, questionLimit } from "./questions";

  let {
    content = $bindable(),
    activeId = $bindable(),
    bank,
    edit
  }: { content: TestContent; activeId: string; bank: BankItem[]; edit: (index: number) => void } = $props();
  let picker: StructurePicker;
  let panel = $state<StructureSettings>();
  let list: HTMLOListElement;
  let dragging = $state(-1);
  let target = $state(-1);
  const managed = $derived(content.settings.navigation === "SharedAndControlled");
  const questions = $derived(new Map(content.questions.map((question) => [question.questionId, question])));
  const groups = $derived(groupsOf(content.structure));
  const reserved = $derived(new Set(content.structure.filter((s) => s.kind === "Fixed").flatMap((s) => s.questionIds)));
  const rows = $derived(groups.map((group) => ({ ...group, ...settings(group, questions, managed, reserved) })));
  const index = $derived(
    Math.max(
      0,
      rows.findIndex((row) => row.slots.some((slot) => slot.slotId === activeId))
    )
  );
  const row = $derived(rows[index]);
  const points = $derived(totalScore(rows));
  const incomplete = $derived(rows.some((row) => !row.members.length));
  const valid = $derived(assignedQuestions(content.structure));
  const shuffled = $derived(content.settings.questionOrder === "Random");

  onMount(() => {
    void reveal();
  });
  export async function focusIssue(position: number | undefined, path: string) {
    if (position === undefined) return;
    activeId = content.structure[position]?.slotId ?? "";
    await reveal();
    await panel?.focusIssue(path);
  }
  async function reveal(focus = false) {
    await tick();
    const item = list?.querySelector<HTMLButtonElement>("[aria-current]");
    item?.scrollIntoView({ block: "nearest" });
    if (focus) item?.focus({ preventScroll: true });
  }
  function apply(slots: Slot[], extra: Question[], id: string) {
    content.questions.push(...extra);
    content.structure = slots;
    activeId = id;
    void reveal(true);
  }
  function move(to: number, from = index) {
    if (to < 0 || to >= rows.length || from === to) return;
    activeId = rows[from].slot.slotId;
    content.structure = moveGroup(groups, from, to);
    void reveal();
  }
  function remove() {
    const before = content.structure;
    const id = row.slot.slotId;
    const next = before.toSpliced(row.start, row.slots.length);
    activeId = rows[index + 1]?.slot.slotId ?? rows[index - 1]?.slot.slotId ?? "";
    content.structure = next;
    const snapshot = JSON.stringify(next);
    toast.success("Убрано из структуры. Вопросы остались в тесте.", {
      action: {
        label: "Вернуть",
        onClick: () => {
          if (JSON.stringify(content.structure) !== snapshot) {
            toast.info("Структура изменилась. Добавьте вопросы заново.");
            return;
          }
          content.structure = before;
          activeId = id;
          void reveal(true);
        }
      }
    });
    void reveal(true);
  }
  function update(values: Partial<Pick<Slot, "maxPoints" | "questionDurationSeconds">>) {
    for (const slot of row.slots) Object.assign(slot, values);
  }
  function resize(count: number) {
    const changed = row.slots.slice(0, count);
    while (changed.length < count)
      changed.push({ ...row.slot, slotId: crypto.randomUUID(), questionIds: [...row.slot.questionIds] });
    const next = content.structure.toSpliced(row.start, row.slots.length, ...changed);
    if (!assignedQuestions(next) && valid) return false;
    activeId = row.slot.slotId;
    content.structure = next;
    return true;
  }
  function dragOver(event: DragEvent, i: number) {
    if (dragging < 0 || !(event.currentTarget instanceof HTMLElement)) return;
    event.preventDefault();
    const rect = event.currentTarget.getBoundingClientRect();
    target = i + (event.clientY > rect.top + rect.height / 2 ? 1 : 0);
  }
  function drop(event: DragEvent) {
    if (dragging < 0 || target < 0) return;
    event.preventDefault();
    move(target > dragging ? target - 1 : target, dragging);
    dragging = target = -1;
  }
</script>

<div class="structure">
  <section class="plan">
    <header>
      <div>
        <h2>Вариант студента</h2>
        <p>
          {questionCount(content.structure.length)} · {incomplete
            ? "Не все вопросы выбраны"
            : points === undefined
              ? "Баллы зависят от выбора"
              : pointsLabel(points)}
        </p>
      </div>
      <div class="line">
        <button onclick={() => picker.open("Fixed")} disabled={content.structure.length >= questionLimit}
          ><Icon data={Add01Icon} />Добавить вопросы</button
        >
        <button class="primary" onclick={() => picker.open("Random")}
          ><Icon data={Flowchart01Icon} />Случайная группа</button
        >
      </div>
    </header>
    <div class="order">
      <Switch
        stable
        label="Перемешивать вопросы"
        bind:checked={() => shuffled, (on) => (content.settings.questionOrder = on ? "Random" : "Preserve")}
      />
      <SettingHint
        label="Перемешивать вопросы"
        text="Сначала формируется вариант без повторов. Затем перемешиваются все вопросы, включая выбранные из групп."
      />
      {#if shuffled}<small>Весь вариант в случайном порядке</small>{/if}
    </div>
    {#if !valid && !incomplete}
      <p class="error" role="alert">
        Не хватает разных вопросов. Проверьте состав групп и количество выдаваемых вопросов.
      </p>
    {/if}
    <ol bind:this={list}>
      {#each rows as item, i (item.slot.slotId)}
        {@const random = item.slot.kind === "Random"}
        {@const invalid =
          !item.members.length ||
          item.slots.length > item.available.length ||
          (item.score != null && (item.score <= 0 || item.score > 10000)) ||
          (item.time != null && (item.time < 0 || (item.slot.questionDurationSeconds ?? 0) > 86400))}
        <li
          class:random
          class:invalid
          class:selected={i === index}
          class:dragging={dragging === i}
          class:before={target === i}
          class:after={target === rows.length && i === rows.length - 1}
          ondragover={(event) => dragOver(event, i)}
          ondrop={drop}
        >
          <button
            class="grip"
            aria-label={"Переместить позицию " + positionLabel(item)}
            title="Перетащите или используйте стрелки вверх и вниз"
            draggable="true"
            ondragstart={(event) => {
              dragging = i;
              event.dataTransfer?.setData("text/plain", positionLabel(item));
            }}
            ondragend={() => (dragging = target = -1)}
            onkeydown={(e) => {
              if (e.key !== "ArrowUp" && e.key !== "ArrowDown") return;
              e.preventDefault();
              const handle = e.currentTarget;
              move(i + (e.key === "ArrowUp" ? -1 : 1), i);
              void tick().then(() => handle.focus());
            }}
            onclick={() => (activeId = item.slot.slotId)}><Icon data={DragDropVerticalIcon} size={19} /></button
          >
          <button
            class="entry"
            aria-current={i === index ? "step" : undefined}
            onclick={() => (activeId = item.slot.slotId)}
          >
            <span class="position">{positionLabel(item)}</span>
            <span class="description">
              {#if !item.members.length}
                <strong class="field-error">{random ? "В группе нет вопросов" : "Вопрос не выбран"}</strong>
              {:else if random}
                <strong
                  ><Icon data={Flowchart01Icon} size={18} />Случайно {item.slots.length} из {item.available
                    .length}</strong
                >
                <small>{item.available.map((q) => q.content || "Без текста").join(" · ")}</small>
              {:else}
                <span>{item.members[0]?.content || "Без текста"}</span>
              {/if}
              {#if invalid && item.members.length}<small class="field-error">Проверьте настройки</small>{/if}
            </span>
            {#if item.members.length}
              <span class="score"
                >{item.score === undefined
                  ? "Разные баллы"
                  : (item.slots.length > 1 ? "по " : "") + pointsLabel(item.score)}</span
              >
              <span class="time"
                ><Icon data={Clock01Icon} size={17} />{item.time === undefined
                  ? "Разное время"
                  : item.time < 0
                    ? "Проверьте время"
                    : timeLimit(item.time)}</span
              >
            {/if}
          </button>
        </li>
      {:else}
        <li class="empty">
          <h3>Соберите вариант теста</h3>
          <p class="quiet">Добавьте конкретные вопросы или соберите группу для случайного выбора.</p>
          {#if !content.questions.length}<button onclick={() => edit(0)}>Создать вопросы</button>{/if}
        </li>
      {/each}
    </ol>
  </section>
  {#if row}
    {#key row.slot.slotId + ":" + row.slot.questionIds.join(",")}
      <StructureSettings
        bind:this={panel}
        {row}
        {groups}
        {index}
        {managed}
        {move}
        {remove}
        {update}
        {resize}
        capacity={questionLimit - content.structure.length}
        pick={() => picker.open(row.slot.kind, row)}
        edit={(id) => edit(content.questions.findIndex((question) => question.questionId === id))}
      />
    {/key}
  {/if}
</div>
<StructurePicker bind:this={picker} {content} {bank} {apply} />

<style>
  .structure {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, clamp(21rem, 36%, 36rem));
    gap: 1.25rem;
    container: structure / inline-size;
    height: 100%;
    min-height: 26rem;
  }
  .plan {
    container-type: inline-size;
    display: flex;
    flex-direction: column;
    min-width: 0;
    min-height: 0;
    padding: 1.25rem 0 1rem;
  }
  .plan:only-child {
    grid-column: 1/-1;
  }
  header,
  .order,
  .entry,
  .time,
  .description strong,
  li {
    display: flex;
    align-items: center;
  }
  header {
    justify-content: space-between;
    flex-wrap: wrap;
    gap: 0.75rem;
  }
  header .line {
    gap: 0.5rem;
  }
  header button {
    min-height: 2.5rem;
  }
  header h2 {
    font-size: 1.5rem;
  }
  header p {
    margin-top: 0.375rem;
    color: var(--muted);
  }
  .order {
    flex-wrap: wrap;
    gap: 0.375rem;
    margin: 0.875rem 0 0.625rem;
  }
  .order small {
    margin-left: auto;
  }
  ol {
    flex: 1;
    overflow: auto;
    scrollbar-width: thin;
    margin: 0;
    padding: 0;
    list-style: none;
    border-top: 1px solid var(--border);
  }
  li {
    position: relative;
    border-bottom: 1px solid var(--border);
    border-left: 0.25rem solid transparent;
  }
  li.random {
    border-left-color: var(--accent);
  }
  li.selected {
    background: var(--primary-tint);
    border-left-color: var(--primary);
  }
  li.invalid {
    border-left-color: var(--danger);
  }
  li:not(.selected):hover {
    background: var(--editor-surface);
  }
  li.dragging {
    opacity: 0.5;
  }
  li.before::before,
  li.after::after {
    position: absolute;
    inset: 0 0 auto;
    content: "";
    height: 0.1875rem;
    background: var(--primary);
  }
  li.after::after {
    inset: auto 0 0;
  }
  button.entry,
  button.grip {
    border: 0;
    background: transparent;
    color: var(--text);
    font-weight: 450;
    font-size: 1rem;
    min-height: 4.125rem;
    padding: 0.875rem 1rem 0.875rem 0.25rem;
  }
  button.entry {
    display: grid;
    grid-template-columns: 4rem minmax(0, 1fr) fit-content(7rem) 8rem;
    gap: 0.875rem;
    text-align: left;
    width: 100%;
    min-width: 0;
  }
  button.entry:enabled:hover,
  button.grip:enabled:hover {
    background: transparent;
  }
  button.entry:enabled:active {
    transform: none;
  }
  button.grip {
    color: var(--muted);
    padding-inline: 0.5rem;
    cursor: grab;
  }
  .position {
    color: var(--muted);
    font-weight: 600;
    font-variant-numeric: tabular-nums;
    text-align: center;
  }
  .selected .position,
  .selected .description,
  .description strong {
    color: var(--primary);
    font-weight: 600;
  }
  .description {
    min-width: 0;
    overflow-wrap: anywhere;
  }
  .description > span,
  .description small:not(.field-error) {
    display: -webkit-box;
    line-clamp: 2;
    -webkit-line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
  }
  .description strong,
  .time {
    gap: 0.5rem;
  }
  .description strong.field-error {
    color: var(--danger);
  }
  .description small {
    display: block;
    margin-top: 0.25rem;
    font-weight: 400;
  }
  .score,
  .time {
    font-size: 0.875rem;
    overflow-wrap: anywhere;
    font-variant-numeric: tabular-nums;
    justify-self: end;
    text-align: right;
  }
  .time {
    color: var(--muted);
  }
  .empty {
    display: grid;
    justify-items: center;
    gap: 1rem;
    padding: 5rem 1rem;
    border: none;
  }
  @container (width < 37rem) {
    header button {
      padding-inline: 0.625rem;
    }
    button.entry {
      grid-template-columns: 4rem minmax(0, 1fr) minmax(0, 8rem);
      gap: 0.375rem 0.5rem;
      padding: 0.75rem 0.5rem 0.75rem 0;
    }
    .position {
      grid-row: 1 / 3;
    }
    .description {
      grid-column: 2 / -1;
    }
    .score {
      justify-self: start;
      text-align: left;
    }
  }
  @container (width < 23rem) {
    header .line {
      width: 100%;
    }
    header button {
      flex: 1;
      padding-inline: 0.25rem;
    }
    header button :global(svg) {
      display: none;
    }
    .order {
      margin: 0.5rem 0;
    }
    .order small {
      display: none;
    }
    button.entry {
      grid-template-columns: minmax(2rem, max-content) minmax(0, 1fr) fit-content(7rem);
      padding-right: 0.25rem;
    }
  }
  @container structure (width < 45rem) {
    .plan:not(:only-child) {
      grid-column: 1 / -1;
      min-height: min-content;
      padding-block: 0.75rem;
    }
    ol {
      height: 12rem;
      flex: 1 0 12rem;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    li {
      transition:
        background-color var(--motion-color),
        border-color var(--motion-color);
    }
  }
</style>
