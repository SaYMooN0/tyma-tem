<script lang="ts">
  import type { BankItem } from "$lib/ts/backend/tests-storage";
  import { tick } from "svelte";
  import Dialog from "../Dialog.svelte";
  import { matches, pointsLabel, questionKinds } from "./questions";
  import type { Question } from "$lib/ts/backend/questions";
  let { bank, available, add }: { bank: BankItem[]; available: number; add: (questions: Question[]) => void } =
    $props();
  let dialog: Dialog;
  let search = $state<HTMLInputElement>();
  let query = $state("");
  let selected = $state<number[]>([]);
  let opened = $state(false);
  const found = $derived(
    bank
      .map((item, index) => ({ ...item, index }))
      .filter((item) => matches(item.question, query, undefined, item.testName))
  );
  export async function open() {
    query = "";
    selected = [];
    opened = true;
    dialog.open();
    await tick();
    search?.focus();
  }
</script>

<Dialog bind:this={dialog} label="Банк вопросов" width="50rem" onclose={() => (opened = false)}>
  {#if opened}
    <div class="bank">
      <input
        type="search"
        bind:this={search}
        bind:value={query}
        aria-label="Поиск по тексту"
        placeholder="Текст вопроса, тип или название теста"
      />
      <div class="results">
        {#each found as { question, testName, index } (index)}
          <label>
            <input
              type="checkbox"
              checked={selected.includes(index)}
              onchange={(e) =>
                (selected = e.currentTarget.checked ? [...selected, index] : selected.filter((i) => i !== index))}
              disabled={!selected.includes(index) && selected.length >= available}
            />
            <span
              >{question.content || "Без текста"}<small
                >{testName} · {questionKinds[question.kind]} · {pointsLabel(question.maxPoints)}</small
              ></span
            >
          </label>
        {:else}
          <p class="quiet">
            {bank.length ? "Вопросы не найдены" : "В банке пока нет вопросов из опубликованных тестов."}
          </p>
        {/each}
      </div>
    </div>
  {/if}
  {#snippet actions()}
    <small role="status">Выбрано {selected.length} из {available} доступных мест</small>
    <button onclick={() => dialog.close()}>Отмена</button>
    <button
      class="primary"
      disabled={!selected.length || selected.length > available}
      onclick={() => {
        add(selected.map((i) => bank[i].question));
        dialog.close();
      }}>Добавить в тест</button
    >
  {/snippet}
</Dialog>

<style>
  .bank {
    display: grid;
    gap: 0.75rem;
    min-width: 0;
    grid-template-columns: minmax(0, 1fr);
  }
  .results {
    height: min(32rem, 48dvh);
    overflow: auto;
    scrollbar-width: thin;
  }
  label {
    display: flex;
    align-items: start;
    padding: 0.875rem;
    gap: 0.875rem;
    overflow-wrap: anywhere;
    border-bottom: 1px solid var(--border);
    font-size: 1rem;
    font-weight: 450;
  }
  label:hover,
  label:has(:checked) {
    background: var(--primary-tint);
  }
  input[type="checkbox"] {
    margin-top: 0.125rem;
  }
  small {
    display: block;
    margin-top: 0.25rem;
  }
  small[role] {
    margin: 0 auto 0 0;
  }
</style>
