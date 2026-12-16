<script lang="ts">
  import { tick } from "svelte";
  import { userLabel } from "$lib/api";
  import { Cancel01Icon } from "$lib/icons/ui";
  import type { User } from "$lib/ts/backend/identity";
  import Icon from "../Icon.svelte";
  import PageControls from "../PageControls.svelte";
  import ParticipantFilter from "./ParticipantFilter.svelte";
  import { filterStudents } from "./participant-selection";

  let {
    ids,
    students,
    disabled,
    remove,
    browse
  }: {
    ids: string[];
    students: ReadonlyMap<string, User>;
    disabled: boolean;
    remove: (id: string) => void;
    browse: () => void;
  } = $props();

  let query = $state("");
  let current = $state(1);
  let container: HTMLDivElement;
  const pageSize = 8;
  const result = $derived(filterStudents(ids, students, query));
  const pages = $derived(Math.ceil(result.length / pageSize));
  const page = $derived(Math.min(current, Math.max(1, pages)));
  const visible = $derived(result.slice((page - 1) * pageSize, page * pageSize));

  async function discard(id: string, index: number) {
    remove(id);
    await tick();
    const buttons = container.querySelectorAll<HTMLButtonElement>("li button");
    (buttons[Math.min(index, buttons.length - 1)] ?? container.querySelector("input,button"))?.focus();
  }
</script>

<div class="chosen" bind:this={container}>
  {#if ids.length}
    <ParticipantFilter
      id="selected-search"
      placeholder="Поиск по ФИО или группе среди выбранных"
      {query}
      {disabled}
      change={(value) => {
        query = value;
        current = 1;
      }}
    />
    <ul aria-label="Студенты, добавленные отдельно">
      {#each visible as id, i (id)}
        {@const user = students.get(id)}
        {@const name = user ? userLabel(user) : "Студент не найден · " + id}
        {@const action = "Убрать " + name}
        <li>
          <span class="break">{name}</span>
          <small>{user?.groupId ?? ""}</small>
          <button
            type="button"
            class="remove"
            aria-label={action}
            title={action}
            onclick={() => discard(id, i)}
            {disabled}
          >
            <Icon data={Cancel01Icon} />
          </button>
        </li>
      {:else}
        <li class="quiet" role="status">Среди выбранных студентов совпадений нет.</li>
      {/each}
    </ul>
    <PageControls
      {page}
      {pages}
      label="Страницы выбранных студентов"
      change={(next) => (current = next)}
      busy={disabled}
    />
  {:else}
    <div class="line">
      <small>Отдельные студенты пока не выбраны.</small>
      <button type="button" onclick={browse}>Перейти к поиску</button>
    </div>
  {/if}
</div>

<style>
  .chosen {
    display: grid;
    gap: 0.5rem;
  }
  ul {
    padding: 0;
    margin: 0;
    list-style: none;
  }
  li {
    display: flex;
    align-items: center;
    gap: 0.875rem;
    min-height: 2.75rem;
    padding: 0.375rem 0.5rem;
    font-size: 0.9375rem;
  }
  li + li {
    border-top: 1px solid var(--border);
  }
  li span {
    flex: 1;
  }
  .remove {
    min-height: 2rem;
    width: 2rem;
    border: none;
    padding: 0;
    color: var(--muted);
  }
  .remove:enabled:hover {
    background: color-mix(in srgb, var(--danger) 7%, var(--surface));
    color: var(--danger);
  }
</style>
