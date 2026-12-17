<script lang="ts">
  import { tick } from "svelte";
  import { groups, category, type Distribution } from "$lib/monitoring/signals";
  import { eventInfo } from "$lib/monitoring/event-presentation";
  import type { EventKind } from "$lib/monitoring/events";

  let {
    data,
    chosen,
    ranked,
    select,
    changeView,
    examine,
    name,
    attemptOrder = false,
    single = false
  }: {
    data: Distribution;
    chosen: string;
    ranked: boolean;
    select: (id: string) => void;
    changeView: (value: boolean) => void;
    examine: (id: string, person?: string, kind?: EventKind) => void;
    name: (id: string) => string;
    attemptOrder?: boolean;
    single?: boolean;
  } = $props();

  const peak = $derived(data.ranked[0]);
  const current = $derived(data.byId.get(chosen) ?? peak);
  const items = $derived(ranked ? data.ranked : data.questions);
  const active = $derived(current?.id);
  type Item = Distribution["questions"][number];
  function label(item: Item) {
    return item.number ? "№" + item.number : "ID " + item.id.slice(0, 6);
  }
  function description(item: Item) {
    return [
      "Вопрос " + label(item),
      item.title,
      "Сигналов " + item.total,
      "Студентов " + item.people.size,
      ...groups.flatMap((group, index) => (item.counts[index] ? [group.label + " " + item.counts[index]] : []))
    ]
      .filter(Boolean)
      .join(" · ");
  }
  let plot = $state<HTMLDivElement>();
  let moreTypes = $state(false);
  let morePeople = $state(false);
  function reveal() {
    const button = plot?.querySelector<HTMLButtonElement>('[aria-pressed="true"]');
    if (!plot || !button) return;
    if (ranked) plot.scrollTop = button.offsetTop - (plot.clientHeight - button.offsetHeight) / 2;
    else plot.scrollLeft = button.offsetLeft - (plot.clientWidth - button.offsetWidth) / 2;
  }
  $effect(() => {
    void active;
    void ranked;
    void plot;
    void tick().then(reveal);
  });
  function navigate(event: KeyboardEvent, index: number) {
    const target =
      event.key === "Home"
        ? 0
        : event.key === "End"
          ? items.length - 1
          : event.key === (ranked ? "ArrowDown" : "ArrowRight")
            ? index + 1
            : event.key === (ranked ? "ArrowUp" : "ArrowLeft")
              ? index - 1
              : -1;
    if (!items[target]) return;
    event.preventDefault();
    plot?.querySelectorAll("button")[target]?.focus({ preventScroll: true });
    select(items[target].id);
  }
</script>

{#if data.total && current}
  <section class="summary" aria-label="Сигналы по вопросам">
    <div class="spread">
      <h3>Сигналы по вопросам</h3>
      <div class="view" role="group" aria-label="Вид диаграммы">
        <button aria-pressed={!ranked} onclick={() => changeView(false)}>Столбцы</button>
        <button aria-pressed={ranked} onclick={() => changeView(true)}>Рейтинг</button>
      </div>
    </div>
    <div class="analysis">
      <div class="chart">
        <div class="spread">
          <button
            class="peak"
            onclick={() => {
              select(peak.id);
              reveal();
            }}>Пик · {label(peak)} · {peak.total}</button
          >
          <select aria-label="Перейти к вопросу" value={current.id} onchange={(e) => select(e.currentTarget.value)}>
            {#each data.questions as item (item.id)}<option value={item.id}>Вопрос {label(item)} · {item.total}</option
              >{/each}
          </select>
        </div>
        <div
          class="plot"
          class:ranked
          bind:this={plot}
          role="group"
          aria-label={ranked ? "Вопросы по числу сигналов" : "Высота столбца показывает число сигналов"}
        >
          {#each items as item, i (item.id)}
            <button
              aria-pressed={item === current}
              tabindex={item === current ? 0 : -1}
              aria-label={description(item)}
              title={description(item)}
              onclick={() => select(item.id)}
              onkeydown={(e) => navigate(e, i)}
            >
              {#if ranked}<span class="value">{item.total}</span>{/if}
              <span class="track" style:--amount={(item.total / peak.total) * 100 + "%"}>
                {#if !ranked}<span class="value">{item.total}</span>{/if}
                <span class="bar">
                  {#each groups as part, j}
                    {#if item.counts[j]}
                      <span style:background={part.color} style:flex={item.counts[j]}></span>
                    {/if}
                  {/each}
                </span>
              </span>
              <span class="number">{label(item)}</span>
              {#if ranked}<span class="students">{item.people.size} чел.</span>{/if}
            </button>
          {/each}
        </div>
        <div class="legend" role="group" aria-label={"Категории вопроса " + label(current)}>
          {#each groups as group, i}<span
              ><i style:background={group.color}></i>{group.label} <b>{current.counts[i]}</b></span
            >{/each}
        </div>
        <p class="quiet">
          {attemptOrder
            ? "Номера совпадают с порядком вопросов в этой попытке."
            : peak.number
              ? "Номера из опубликованного теста. Суммируем сигналы по одному вопросу во всех вариантах независимо от порядка."
              : "Сравнение по идентификаторам вопросов. Номера теста недоступны."}
        </p>
      </div>
      <section class="details">
        <div aria-live="polite">
          <h3>Вопрос {label(current)}</h3>
          {#if current.title}<p class="topic" title={current.title}>{current.title}</p>{/if}
          <div class="totals">Сигналов <b>{current.total}</b> · Студентов <b>{current.people.size}</b></div>
        </div>
        {#if current.total}
          <div class="spread">
            <h4>Типы сигналов · {current.types.size}</h4>
            {#if current.types.size > 3}
              <button class="more" aria-expanded={moreTypes} onclick={() => (moreTypes = !moreTypes)}
                >{moreTypes ? "Свернуть" : "Ещё " + (current.types.size - 3)}</button
              >
            {/if}
          </div>
          <div class="list" class:expanded={moreTypes}>
            {#each [...current.types].sort((a, b) => b[1] - a[1]) as [kind, count] (kind)}
              <button onclick={() => examine(current.id, "", kind)}>
                <i style:background={groups[category[kind] ?? 0].color}></i>
                <span>{eventInfo[kind].label}</span><b>{count}</b>
              </button>
            {/each}
          </div>
          {#if !single}
            <div class="spread">
              <h4>Студенты · {current.people.size}</h4>
              {#if current.people.size > 3}
                <button class="more" aria-expanded={morePeople} onclick={() => (morePeople = !morePeople)}
                  >{morePeople ? "Свернуть" : "Ещё " + (current.people.size - 3)}</button
                >
              {/if}
            </div>
            <div class="list" class:expanded={morePeople}>
              {#each [...current.people].sort((a, b) => b[1] - a[1]) as [id, count] (id)}
                <button onclick={() => examine(current.id, id)}><span>{name(id)}</span><b>{count}</b></button>
              {/each}
            </div>
          {/if}
          <button class="primary" onclick={() => examine(current.id)}>Сигналы вопроса · {current.total}</button>
        {:else}
          <p class="quiet">Сигналов нет. Вопрос мог не попасть в вариант.</p>
        {/if}
      </section>
    </div>
  </section>
{:else}
  <p class="notice">Сигналов браузера пока нет.</p>
{/if}

<style>
  .summary,
  .chart,
  .details {
    display: grid;
    min-width: 0;
    gap: 0.625rem;
    align-content: start;
  }
  .analysis {
    display: grid;
    grid-template-columns: minmax(0, 1.8fr) minmax(18rem, 1fr);
    gap: 1.25rem;
  }
  .view {
    display: flex;
    padding: 0.1875rem;
    background: var(--editor-surface);
    border-radius: var(--radius-large);
  }
  .view button {
    background: transparent;
    border-color: transparent;
    padding: 0.375rem 0.75rem;
    min-height: 2.25rem;
  }
  .view [aria-pressed="true"] {
    background: var(--surface);
    border-color: var(--primary-border);
  }
  .chart select {
    width: auto;
    font-size: 0.875rem;
    max-width: 60%;
  }
  .peak {
    border: none;
    background: var(--primary-tint);
    padding-inline: 0.625rem;
  }
  .plot {
    position: relative;
    display: flex;
    align-items: stretch;
    height: 17rem;
    overflow: auto;
    overscroll-behavior: contain;
    gap: 0.125rem;
    scrollbar-width: thin;
    padding: 0.25rem 0;
    font-variant-numeric: tabular-nums;
  }
  .plot button {
    display: flex;
    flex-direction: column;
    flex: 1 0 2.85rem;
    gap: 0.35rem;
    min-width: max-content;
    max-width: 6rem;
    padding: 0.375rem 0.25rem;
    background: transparent;
    border-color: transparent;
    font-size: 0.8125rem;
    color: var(--muted);
  }
  .plot button[aria-pressed="true"] {
    background: var(--primary-tint);
    border-color: var(--primary-border);
    color: var(--primary);
  }
  .plot button:focus-visible {
    outline-offset: -3px;
  }
  .plot:not(.ranked) {
    justify-content: safe center;
  }
  .plot:not(.ranked) .track {
    position: relative;
    margin-top: 1.625rem;
  }
  .plot:not(.ranked) .value {
    position: absolute;
    bottom: calc(var(--amount) + 0.25rem);
  }
  .track {
    flex: 1;
    display: flex;
    align-items: end;
    width: 100%;
    justify-content: center;
    border-bottom: 1px solid var(--border-strong);
  }
  .bar {
    display: flex;
    flex-direction: column-reverse;
    height: var(--amount);
    width: 70%;
    max-width: 2.5rem;
    overflow: hidden;
    border-radius: 0.25rem 0.25rem 0 0;
  }
  .value {
    color: var(--text);
    font-weight: 650;
  }
  .ranked {
    flex-direction: column;
  }
  .ranked button {
    flex-direction: row;
    gap: 0.75rem;
    max-width: none;
    min-width: 0;
    flex: 0 0 2.625rem;
    padding-inline: 0.5rem;
  }
  .ranked .number {
    order: -1;
    min-width: 3rem;
    text-align: left;
  }
  .ranked .track {
    justify-content: start;
    align-items: center;
    border-bottom: 0;
    height: 0.875rem;
    background: var(--editor-surface);
  }
  .ranked .bar {
    height: 100%;
    width: var(--amount);
    max-width: none;
    flex-direction: row;
    border-radius: 0 0.25rem 0.25rem 0;
  }
  .ranked .value {
    order: 1;
  }
  .students {
    order: 2;
    font-weight: 400;
  }
  .legend,
  .legend span {
    display: flex;
    align-items: center;
    gap: 0.375rem;
  }
  .legend {
    flex-wrap: wrap;
    gap: 0.375rem 0.875rem;
    font-size: 0.8125rem;
  }
  i {
    display: inline-block;
    width: 0.6875rem;
    height: 0.6875rem;
    border-radius: 0.1875rem;
    flex: none;
  }
  .details {
    background: var(--editor-surface);
    border-radius: var(--radius-large);
    padding: 1rem;
  }
  .topic,
  .totals {
    font-size: 0.875rem;
    margin-top: 0.25rem;
    overflow-wrap: anywhere;
  }
  .topic {
    max-height: 3.85rem;
    overflow: auto;
  }
  .totals {
    color: var(--muted);
  }
  b {
    color: var(--text);
    font-weight: 650;
    font-variant-numeric: tabular-nums;
  }
  .list {
    display: grid;
    max-height: 17.5rem;
    overflow: auto;
    scrollbar-width: thin;
    overscroll-behavior: contain;
  }
  .list:not(.expanded) button:nth-child(n + 4) {
    display: none;
  }
  .more {
    padding: 0.25rem 0.5rem;
    min-height: 2rem;
    font-size: 0.8125rem;
    background: transparent;
    border: none;
  }
  .details > .spread {
    gap: 0.25rem;
  }
  .list button {
    border: none;
    text-align: left;
    justify-content: start;
    padding: 0.375rem 0.5rem;
    overflow-wrap: anywhere;
    min-height: 2.5rem;
  }
  .list button:focus-visible {
    outline-offset: -3px;
  }
  .list b {
    margin-left: auto;
  }
  h4 {
    font-size: 0.875rem;
    margin: 0;
  }
  @container (width<51rem) {
    .analysis {
      grid-template-columns: minmax(0, 1fr);
      gap: 0.75rem;
    }
    .plot {
      height: 11rem;
    }
    .chart .quiet {
      font-size: 0.8125rem;
    }
    .details {
      gap: 0.375rem;
    }
    .details {
      padding: 0.75rem;
    }
    .chart select {
      padding-inline: 0.4rem;
    }
    .chart .spread {
      gap: 0.375rem;
    }
    .legend span {
      font-size: 0.75rem;
      gap: 0.25rem;
    }
    .legend {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 0.375rem;
    }
    .summary > .spread {
      gap: 0.5rem;
    }
  }
</style>
