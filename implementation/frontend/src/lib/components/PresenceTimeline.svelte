<script lang="ts">
  import type { AttemptLog } from "$lib/ts/backend/monitoring";
  import { duration, clock } from "$lib/monitoring/format";
  let { log, interval = $bindable() }: { log: AttemptLog; interval: number | null } = $props();
  const start = $derived(Date.parse(log.startedAt ?? log.observedAt));
  const labels = { active: "В окне", away: "Вне окна", unknown: "Нет данных" };
</script>

<div class="presence">
  <div class="line">
    <strong>Длительность · {duration(log.durationMs)}</strong>
    <span>Вне окна · {duration(log.awayMs)}</span>
    <span>Без данных · {duration(log.unknownMs)}</span>
    {#if log.intervals.length}
      <select
        aria-label="Интервалы присутствия"
        value={interval ?? ""}
        onchange={(e) => (interval = e.currentTarget.value === "" ? null : Number(e.currentTarget.value))}
      >
        <option value="">Вся попытка</option>
        {#each log.intervals as item, i}
          <option value={i}>{labels[item.kind]} · {clock(item.from)} – {clock(item.to)}</option>
        {/each}
      </select>
    {/if}
  </div>
  {#if log.durationMs && log.startedAt}
    <div class="scale" aria-hidden="true">
      {#each log.intervals as item, i}
        <span
          class={item.kind}
          class:selected={interval === i}
          style:left={(100 * (item.from - start)) / log.durationMs + "%"}
          style:width={(100 * (item.to - item.from)) / log.durationMs + "%"}
        ></span>
      {/each}
    </div>
    <div class="spread">
      <small>{clock(start)}</small>
      <small>{clock(start + log.durationMs)}</small>
    </div>
  {/if}
</div>

<style>
  .presence {
    min-width: 0;
  }
  .line {
    font-size: 0.875rem;
    gap: 0.5rem 1rem;
  }
  .line span {
    display: inline-flex;
    gap: 0.375rem;
    align-items: center;
  }
  .line span::before {
    content: "";
    width: 0.75rem;
    height: 0.75rem;
    border-radius: 0.125rem;
    background: var(--warning);
  }
  .line span:last-of-type::before {
    background: var(--border-strong);
  }
  select {
    width: auto;
    margin-left: auto;
    font-size: 0.875rem;
  }
  .scale {
    background: var(--accent);
    height: 0.625rem;
    position: relative;
    border-radius: 0.125rem;
    margin-block: 0.5rem 0.25rem;
    overflow: hidden;
  }
  .scale span {
    position: absolute;
    inset-block: 0;
    min-width: 1px;
  }
  .away {
    background: var(--warning);
  }
  .unknown {
    background: var(--border-strong);
  }
  .selected {
    background: var(--primary);
  }
  @container (width<36rem) {
    select {
      width: 100%;
    }
  }
</style>
