<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import { onMount, tick } from "svelte";
  import { toast } from "svelte-sonner";
  import type { Question, TestContent } from "$lib/ts/backend/questions";
  import { questionCount, timeLimit } from "$lib/ts/list-view";
  import {
    Add01Icon,
    Clock01Icon,
    DragDropVerticalIcon,
    Flowchart01Icon,
    ArrowDown01Icon,
    ArrowUp01Icon,
    Edit02Icon,
    Delete02Icon,
    Task01Icon
  } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import Switch from "../Switch.svelte";
  import SettingHint from "../SettingHint.svelte";
  import StructurePicker from "./StructurePicker.svelte";

  import { assignedQuestions, groupsOf, moveGroup, positionLabel, settings, totalScore, type Slot } from "./structure";
  import { pointsLabel, questionLimit } from "./questions";

  let {
    content = $bindable(),
    activeId = $bindable(),
    bank,
    edit
  }: { content: TestContent; activeId: string; bank: BankItem[]; edit: (index: number) => void } = $props();
  let picker: StructurePicker;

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
    if (position === undefined) {
      picker.open();
      return;
    }
    activeId = content.structure[position]?.slotId ?? "";
    await reveal();
    if (row && path) picker.open(row);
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
  function remove(index: number) {
    const row = rows[index];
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

<section class="plan">
  <header>
    <div>
      <h2>Вариант студента</h2>
      <p>
        {questionCount(content.structure.length)} · {incomplete || points === undefined
          ? "Проверьте состав"
          : pointsLabel(points)}
      </p>
    </div>
    <div class="order">
      <Switch
        stable
        label="Перемешивать вопросы"
        bind:checked={() => shuffled, (on) => (content.settings.questionOrder = on ? "Random" : "Preserve")}
      />
      <SettingHint label="Перемешивать вопросы" text="После выбора без повторов перемешиваются все вопросы варианта." />
    </div>
    <button class="primary" onclick={() => picker.open()} disabled={content.structure.length >= questionLimit}
      ><Icon data={Add01Icon} />Добавить место</button
    >
  </header>
  {#if !valid}<p role="alert" class="error">
      Не хватает разных вопросов для варианта без повторов. Расширьте выбор или уменьшите количество.
    </p>{/if}
  <ol bind:this={list}>
    {#each rows as item, i (item.slot.slotId)}
      {@const random = item.slot.kind === "Random"}
      {@const invalid =
        !item.members.length ||
        item.slots.length > item.available.length ||
        item.score === undefined ||
        item.score <= 0 ||
        item.score > 10000 ||
        (item.time ?? 0) < 0 ||
        (item.slot.questionDurationSeconds ?? 0) > 86400}
      <li
        class:random
        class:invalid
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

        <span class="position">{positionLabel(item)}</span>
        <button
          class="entry"
          aria-current={i === index ? "step" : undefined}
          onclick={() => {
            activeId = item.slot.slotId;
            picker.open(item);
          }}
        >
          <span class="kind"
            ><Icon data={random ? Flowchart01Icon : Task01Icon} size={17} />
            {random ? (item.slots.length === 1 ? "Случайный вопрос" : "Список случайных") : "Конкретный вопрос"}
            {#if random}
              · {item.slot.filter?.category || (item.slot.filter ? "Все категории" : "Вручную")}{/if}
          </span>
          <strong
            >{random
              ? item.slots.length +
                " из " +
                item.available.length +
                " " +
                (item.score === undefined ? "" : "по " + pointsLabel(item.score))
              : item.members[0]?.content || "Без текста"}</strong
          >
          {#if invalid}<small class="field-error"
              >{item.members.length && item.score === undefined
                ? "Выберите вопросы с одинаковым баллом"
                : "Проверьте настройки места"}</small
            >{/if}
        </button>
        <div class="meta">
          <b>{item.score == null ? "—" : pointsLabel(item.score * item.slots.length)}</b>
          {#if item.time !== 0}<small
              ><Icon data={Clock01Icon} size={15} />{item.time === undefined
                ? "Разное время"
                : timeLimit(item.time)}</small
            >{/if}
        </div>
        <div class="actions">
          <button title="Выше" aria-label="Выше" disabled={!i} onclick={() => move(i - 1, i)}
            ><Icon data={ArrowUp01Icon} /></button
          >
          <button title="Ниже" aria-label="Ниже" disabled={i === rows.length - 1} onclick={() => move(i + 1, i)}
            ><Icon data={ArrowDown01Icon} /></button
          >
          <button title="Изменить место" aria-label="Изменить место" onclick={() => picker.open(item)}
            ><Icon data={Edit02Icon} /></button
          >
          <button class="remove" title="Убрать место" aria-label="Убрать место" onclick={() => remove(i)}
            ><Icon data={Delete02Icon} /></button
          >
        </div>
        {#if item.members.length}
          <details>
            <summary>{random ? "Вопросы для выбора" : "Текст и настройки вопроса"}</summary>
            {#each item.members as member}
              <button onclick={() => edit(content.questions.indexOf(member))}>
                <span>{member.content || "Без текста"}</span>
                <small>{item.available.includes(member) ? "" : "Закреплён · "}{pointsLabel(member.maxPoints)}</small>
                <Icon data={Edit02Icon} size={16} />
              </button>
            {/each}
          </details>
        {/if}
      </li>
    {:else}
      <li class="empty">
        <Icon data={Flowchart01Icon} size={36} />
        <h3>Добавьте первое место</h3>
        <p>Закрепите конкретный вопрос или настройте случайный выбор одного или нескольких вопросов.</p>
        {#if content.questions.length}
          <button
            onclick={() =>
              apply(
                content.questions.map((q) => ({
                  kind: "Fixed",
                  slotId: crypto.randomUUID(),
                  questionIds: [q.questionId]
                })),
                [],
                ""
              )}>Добавить все вопросы по порядку</button
          >
        {/if}
      </li>
    {/each}
  </ol>
</section>
<StructurePicker bind:this={picker} {content} {bank} {apply} />

<style>
  .plan {
    width: min(100%, 68rem);
    margin: auto;
    padding: 1.625rem 0;
    container-type: inline-size;
  }
  header,
  .order,
  .actions,
  .kind,
  .meta small {
    display: flex;
    align-items: center;
    gap: 0.375rem;
  }
  header {
    flex-wrap: wrap;
    gap: 1rem;
    margin-bottom: 1.5rem;
  }
  header div:first-child {
    margin-right: auto;
  }
  h2 {
    font-size: 1.5rem;
  }
  p {
    color: var(--muted);
    margin-top: 0.375rem;
  }
  ol {
    padding: 0;
    margin: 0;
    list-style: none;
    display: grid;
    gap: 0.75rem;
  }
  li {
    display: grid;
    grid-template-columns: auto 3.25rem minmax(0, 1fr) auto auto;
    align-items: center;
    gap: 0.5rem 0.875rem;
    padding: 1rem 1rem 1rem 0.5rem;
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
    position: relative;
  }
  li.invalid {
    border-color: var(--danger);
  }
  .position {
    display: grid;
    place-items: center;
    min-height: 2.5rem;
    background: var(--editor-surface);
    border-radius: var(--radius-small);
    font-weight: 600;
  }
  .random .position {
    background: var(--primary-tint);
    color: var(--primary);
  }
  .entry,
  .actions button,
  .grip,
  details button {
    border: none;
    background: transparent;
    color: var(--muted);
    padding: 0;
  }
  .grip {
    cursor: grab;
  }
  .actions button,
  .grip {
    width: 2.125rem;
    min-height: 2.125rem;
  }
  .remove:enabled:hover {
    color: var(--danger);
  }
  .entry {
    display: grid;
    gap: 0.375rem;
    text-align: left;
    justify-content: stretch;
    white-space: normal;
    overflow-wrap: anywhere;
  }
  .entry:enabled:hover {
    background: transparent;
  }
  .entry:hover strong,
  .random .kind {
    color: var(--primary);
  }
  .kind,
  summary {
    font-size: 0.8125rem;
    font-weight: 500;
  }
  strong {
    color: var(--text);
    font-size: 1rem;
    font-weight: 550;
    display: -webkit-box;
    line-clamp: 2;
    -webkit-line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
  }
  .meta {
    text-align: right;
    display: grid;
    gap: 0.25rem;
    font-size: 0.9375rem;
  }
  .meta small {
    justify-content: end;
  }
  .actions {
    gap: 0.125rem;
    border-left: 1px solid var(--border);
    padding-left: 0.75rem;
  }
  details {
    grid-column: 3/-1;
    min-width: 0;
  }
  summary {
    color: var(--muted);
    cursor: pointer;
    width: fit-content;
  }
  details button {
    width: 100%;
    padding: 0.625rem;
    text-align: left;
    white-space: normal;
    font-size: 0.875rem;
  }
  details button span {
    margin-right: auto;
    overflow-wrap: anywhere;
  }
  details small {
    flex: none;
  }
  .empty {
    display: flex;
    flex-direction: column;
    text-align: center;
    gap: 1rem;
    padding: clamp(2rem, 10vh, 6rem) 1rem;
    border-style: dashed;
  }
  .empty p {
    max-width: 30rem;
    margin: 0;
    line-height: 1.5;
  }
  li.dragging {
    opacity: 0.5;
  }
  li.before::before,
  li.after::after {
    position: absolute;
    content: "";
    inset: -0.5rem 0 auto;
    height: 3px;
    background: var(--primary);
  }
  li.after::after {
    inset: auto 0 -0.5rem;
  }
  @container (width<45rem) {
    .order {
      order: 2;
      width: 100%;
    }
    li {
      grid-template-columns: auto 1fr auto;
      gap: 0.5rem;
      padding: 0.75rem;
    }
    .grip {
      display: none;
    }
    .position {
      padding: 0.5rem;
    }
    .actions {
      grid-column: 2/-1;
      justify-content: end;
      padding: 0;
      border: none;
    }
    details {
      grid-column: 1/-1;
      grid-row: 3;
    }
    .entry {
      grid-column: 2/-1;
    }
    .meta {
      grid-column: 1/2;
      grid-row: 2;
      font-size: 0.8125rem;
    }
    .meta small {
      white-space: normal;
    }
  }
</style>
