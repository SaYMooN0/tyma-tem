<script lang="ts">
  import { onMount, tick, untrack } from "svelte";
  import { userLabel } from "$lib/api";
  import { Cancel01Icon, ViewIcon } from "$lib/icons/ui";
  import { ApiIdentityService as identity, type GroupSummary, type User } from "$lib/ts/backend/identity";
  import Icon from "../Icon.svelte";
  import Segmented from "../Segmented.svelte";
  import GroupRoster from "./GroupRoster.svelte";
  import ParticipantSearch from "./ParticipantSearch.svelte";
  import SelectedStudents from "./SelectedStudents.svelte";
  import { ParticipantMetadata } from "./participant-directory.svelte";
  import { maxGroups, maxStudents, participantSelection } from "./participant-selection";

  let {
    token,
    groupIds = $bindable(),
    studentIds = $bindable(),
    total = $bindable(),
    individualCount = $bindable(),
    disabled
  }: {
    token: string;
    groupIds: string[];
    studentIds: string[];
    total: number;
    individualCount: number;
    disabled: boolean;
  } = $props();

  const metadata = new ParticipantMetadata();
  // Retain explicit choices while a selected group temporarily covers those students.
  let individualIds = $state(untrack(() => [...studentIds]));
  let tab = $state<"search" | "selected">(untrack(() => (studentIds.length ? "selected" : "search")));
  let container: HTMLDivElement;
  let roster: GroupRoster;
  const selection = $derived(participantSelection(groupIds, individualIds, metadata.groups, metadata.students));
  const options = $derived([
    { value: "search", label: "Поиск" },
    { value: "selected", label: "Выбрано " + selection.individuals.size }
  ] as const);
  const busy = $derived(metadata.state.stateName !== "ready");
  const blocked = $derived(disabled || busy);

  function resolve() {
    void metadata.load(token, groupIds, individualIds);
  }
  onMount(() => {
    resolve();
    return () => metadata.stop();
  });
  $effect(() => {
    total = busy ? 0 : selection.total;
    if (!busy) individualCount = selection.individuals.size;
  });

  function changeGroup(id: string, group?: GroupSummary) {
    if (group) metadata.groups.set(id, group);
    groupIds = selection.selectedGroups.has(id) ? groupIds.filter((item) => item !== id) : [id, ...groupIds];
    studentIds = [...selection.individuals];
  }
  function changeStudent(id: string, student?: User) {
    if (student) metadata.students.set(id, student);
    individualIds = selection.individuals.has(id)
      ? individualIds.filter((item) => item !== id)
      : [id, ...individualIds];
    studentIds = [...selection.individuals];
  }
  async function browse() {
    tab = "search";
    await tick();
    container.querySelector<HTMLInputElement>("#student-search")?.focus();
  }
  async function removeGroup(id: string, index: number) {
    changeGroup(id);
    await tick();
    const remaining = container.querySelectorAll<HTMLButtonElement>(".chosen-groups .remove");
    (
      remaining[Math.min(index, remaining.length - 1)] ?? container.querySelector<HTMLInputElement>("#group-search")
    )?.focus();
  }
</script>

<div class="participants" bind:this={container}>
  <header class="spread">
    <h2>Участники</h2>
    <strong class="numeric" role="status">
      {#if metadata.state.stateName === "loading"}Загружаем состав…
      {:else if metadata.state.stateName === "error" || selection.missing}Состав не подтверждён
      {:else}Итого {selection.total} чел.{/if}
    </strong>
  </header>
  {#if metadata.state.stateName === "error"}
    <div role="alert" class="line error">
      {metadata.state.message}<button type="button" onclick={resolve}>Повторить</button>
    </div>
  {:else if !busy && selection.missing}
    <div role="alert" class="line error">
      Часть участников не найдена. Уберите их из выбора или обновите состав.
      <button type="button" onclick={resolve}>Обновить состав</button>
    </div>
  {/if}
  <section>
    <div class="spread">
      <h3>Группы</h3>
      <small class="numeric">Выбрано {groupIds.length}</small>
    </div>
    <ParticipantSearch
      id="group-search"
      label="Группы"
      placeholder="Поиск по номеру группы"
      pageSize={6}
      grid
      empty="Пока нет групп со студентами."
      {disabled}
      search={(query, page, size, signal) => identity.groups(fetch, token, query, page, size, signal)}
      itemKey={(group) => group.groupId}
    >
      {#snippet children(group)}
        {@const checked = selection.selectedGroups.has(group.groupId)}
        <label class="choice group" class:checked>
          <input
            type="checkbox"
            {checked}
            disabled={blocked || (!checked && groupIds.length >= maxGroups)}
            onchange={() => changeGroup(group.groupId, group)}
          />
          <span>{group.groupId}</span>
          <small class="numeric">{group.studentCount} чел.</small>
        </label>
      {/snippet}
    </ParticipantSearch>
    {#if groupIds.length >= maxGroups}<small>Можно выбрать до {maxGroups} групп.</small>{/if}
    {#if groupIds.length}
      <ul class="chosen-groups" aria-label="Выбранные группы">
        {#each groupIds as id, index (id)}
          {@const group = metadata.groups.get(id)}
          {@const show = "Показать состав группы " + id}
          {@const remove = "Убрать группу " + id}
          <li>
            <button type="button" title={show} aria-label={show} aria-haspopup="dialog" onclick={() => roster.show(id)}>
              <Icon data={ViewIcon} size={16} strokeWidth={1.75} />
              {id}
              <span>{group ? group.studentCount + " чел." : busy ? "…" : "не найдена"}</span>
            </button>
            <button
              type="button"
              class="remove"
              title={remove}
              aria-label={remove}
              disabled={blocked}
              onclick={() => removeGroup(id, index)}
            >
              <Icon data={Cancel01Icon} size={16} />
            </button>
          </li>
        {/each}
      </ul>
      {#if !busy && individualIds.length > selection.individuals.size}
        <small>Если убрать группу, студенты, которых вы выбрали отдельно, останутся в назначении.</small>
      {/if}
    {/if}
  </section>
  <section>
    <div class="spread">
      <h3>Отдельные студенты</h3>
      <Segmented label="Отдельные студенты" {options} bind:value={tab} />
    </div>
    {#if individualIds.length >= maxStudents}<small>Можно выбрать до 15 000 студентов отдельно.</small>{/if}
    <div hidden={tab !== "search"}>
      <ParticipantSearch
        id="student-search"
        label="Студенты"
        placeholder="Поиск по ФИО или номеру группы"
        pageSize={7}
        empty="Студенты пока не зарегистрированы."
        {disabled}
        search={(query, page, size, signal) => identity.students(fetch, token, query, page, size, signal)}
        itemKey={(student) => student.userId}
      >
        {#snippet children(student)}
          {@const inGroup = !!student.groupId && selection.selectedGroups.has(student.groupId)}
          {@const checked = inGroup || selection.individuals.has(student.userId)}
          <label class="choice student" class:checked class:included={inGroup}>
            <input
              type="checkbox"
              {checked}
              disabled={blocked || inGroup || (!checked && individualIds.length >= maxStudents)}
              onchange={() => changeStudent(student.userId, student)}
            />
            <span class="break">{userLabel(student)}</span>
            <small>{inGroup ? "В составе группы " : ""}{student.groupId}</small>
          </label>
        {/snippet}
      </ParticipantSearch>
    </div>
    {#if tab === "selected" && !busy}
      <SelectedStudents
        ids={[...selection.individuals]}
        students={metadata.students}
        disabled={blocked}
        remove={changeStudent}
        {browse}
      />
    {:else if tab === "selected" && metadata.state.stateName === "loading"}
      <small>Загружаем выбранных студентов…</small>
    {/if}
  </section>
</div>
<GroupRoster bind:this={roster} {token} />

<style>
  .participants {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 1rem;
  }
  header strong {
    color: var(--primary);
    font-size: 1rem;
    font-weight: 600;
  }
  section {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 0.625rem;
  }
  section + section {
    margin-top: 0.375rem;
    padding-top: 1.25rem;
    border-top: 1px solid var(--border);
  }
  .choice {
    display: flex;
    align-items: center;
    gap: 0.75rem;
    min-height: 2.625rem;
    padding: 0.5rem 0.625rem;
    border-radius: var(--radius);
    font-size: 0.9375rem;
    font-weight: 450;
  }
  .group span {
    white-space: nowrap;
  }
  .choice span {
    flex: 1;
    min-width: 0;
  }
  .choice small {
    flex: none;
    font-weight: 400;
  }
  .group {
    font-weight: 550;
    font-size: 0.875rem;
  }
  .choice.checked {
    background: var(--editor-surface);
  }
  .choice:has(input:enabled):hover,
  .choice:focus-within {
    background: var(--primary-tint);
  }
  .included small {
    color: var(--primary);
    font-weight: 500;
  }
  .chosen-groups {
    display: flex;
    flex-wrap: wrap;
    gap: 0.5rem;
    max-height: 8.5rem;
    padding: 0.25rem;
    margin: 0 -0.25rem;
    list-style: none;
    overflow: auto;
    scrollbar-width: thin;
  }
  .chosen-groups li {
    display: flex;
    border-radius: var(--radius);
    background: var(--primary-tint);
  }
  .chosen-groups button {
    min-height: 2.25rem;
    padding: 0.5rem 0.625rem;
    border: 0;
    background: transparent;
    color: var(--primary);
    font-size: 0.875rem;
    font-weight: 550;
  }
  .chosen-groups .remove {
    width: 2.25rem;
    padding: 0;
  }
  .chosen-groups span {
    color: var(--muted);
    font-weight: 450;
  }
  .chosen-groups button:hover {
    background: color-mix(in srgb, var(--primary) 10%, transparent);
  }
  .chosen-groups .remove:enabled:hover {
    background: color-mix(in srgb, var(--danger) 8%, transparent);
    color: var(--danger);
  }
  @media (prefers-reduced-motion: no-preference) {
    .choice {
      transition: background-color var(--motion-color);
    }
  }
</style>
