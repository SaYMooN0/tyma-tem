<script lang="ts">
  import Segmented from "../Segmented.svelte";
  import { asDate, boundary, duration, type Boundary } from "./period";
  import DateTime from "./DateTime.svelte";
  let {
    start = $bindable(),
    end = $bindable(),
    locked,
    error
  }: {
    start: Boundary;
    end: Boundary;
    locked: boolean;
    error?: string;
  } = $props();
  const options = [
    { value: "Manual", label: "Вручную" },
    { value: "Scheduled", label: "По расписанию" }
  ] as const;
  const from = $derived(asDate(start)),
    to = $derived(asDate(end));
  const span = $derived(from && to ? duration(from, to) : "");

  function setMode(point: Boundary, mode: Boundary["mode"], isEnd: boolean) {
    if (mode === "Scheduled" && !point.date && !point.time) {
      const next = Math.ceil((Date.now() + 60000) / 900000) * 900000;
      const at = isEnd ? (from?.getTime() ?? next) + 3600000 : next;
      Object.assign(point, boundary(new Date(at).toISOString()));
    }
    point.mode = mode;
  }
  function preset(minutes: number) {
    if (from) end = boundary(new Date(+from + minutes * 60000).toISOString());
  }
</script>

<div class="period">
  <div class="heading">
    <h2>Период проведения</h2>
    {#if span}<strong role="status">{span}</strong>{/if}
  </div>
  {#each [start, end] as point, i}
    {@const title = i ? "Завершение" : "Начало"}
    <div class="boundary">
      <span>{title}</span>
      <div class="options">
        <Segmented
          divided
          label={title}
          {options}
          disabled={!i && locked}
          bind:value={() => point.mode, (mode) => setMode(point, mode, i === 1)}
        />
      </div>
      {#if point.mode === "Scheduled"}
        <DateTime update={(field, text) => (point[field] = text)} value={point} label={title} disabled={!i && locked} />
      {:else}
        <small>{i ? "Завершите сессию сами" : locked ? "Сессия уже началась" : "Запустите сессию сами"}</small>
      {/if}
    </div>
  {/each}
  {#if from && end.mode === "Scheduled"}
    <div class="presets">
      <span>Длительность</span>
      {#each [30, 45, 60, 90] as minutes}
        <button type="button" aria-pressed={!!to && +to - +from === minutes * 60000} onclick={() => preset(minutes)}
          >{minutes} мин</button
        >
      {/each}
    </div>
  {/if}
  {#if error}<p class="field-error" role="alert">{error}</p>{/if}
  {#if from && +from <= Date.now() && !locked}<small
      >Время начала уже наступило. Сессия начнётся сразу после сохранения.</small
    >{/if}
</div>

<style>
  .period {
    display: grid;
    gap: 0.75rem;
    container-type: inline-size;
  }
  .heading,
  .presets {
    display: flex;
    align-items: center;
    gap: 0.75rem;
  }
  .heading {
    justify-content: space-between;
    margin-bottom: 0.25rem;
  }
  strong {
    color: var(--primary);
    font-size: 0.875rem;
    font-weight: 600;
  }
  .boundary {
    display: grid;
    grid-template-columns: 7rem 16rem minmax(0, 1fr);
    align-items: center;
    gap: 0.625rem 1rem;
  }
  .boundary > span {
    font-size: 1rem;
    font-weight: 550;
  }
  .presets {
    font-size: 0.875rem;
    color: var(--muted);
    gap: 0.5rem;
    flex-wrap: wrap;
  }
  .options {
    width: min(16rem, 100%);
  }
  .presets span {
    width: 7.5rem;
  }
  .presets button {
    min-height: 2rem;
    padding: 0.25rem 0.75rem;
    border-color: transparent;
    background: var(--editor-surface);
    font-weight: 500;
  }
  .presets button:enabled:hover,
  .presets button[aria-pressed="true"] {
    border-color: var(--primary-border);
    background: var(--primary-tint);
  }
  .field-error {
    font-size: 0.875rem;
  }
  @container (width < 43rem) {
    .boundary {
      grid-template-columns: 16rem minmax(0, 1fr);
      gap: 0.5rem 1rem;
    }
    .boundary > span {
      grid-column: 1/-1;
    }
  }
  @container (width < 32rem) {
    .boundary {
      grid-template-columns: minmax(0, 1fr);
      justify-items: start;
    }
  }
</style>
