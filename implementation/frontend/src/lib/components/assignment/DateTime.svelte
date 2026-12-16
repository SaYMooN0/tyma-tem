<script lang="ts">
  import { Calendar03Icon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import type { Boundary } from "./period";
  let {
    value,
    label,
    disabled,
    update
  }: { value: Boundary; label: string; disabled: boolean; update: (field: "date" | "time", text: string) => void } =
    $props();
  let picker: HTMLInputElement;
  function edit(e: Event, field: "date" | "time") {
    const input = e.currentTarget as HTMLInputElement;
    const raw = input.value;
    let formatted = raw;
    if (/^\d{4}-\d{2}-\d{2}$/.test(raw) && field === "date") formatted = raw.split("-").reverse().join(".");
    else if (input.selectionStart === raw.length && (raw.length >= value[field].length || /^\d+$/.test(raw))) {
      const numbers = raw.replace(/\D/g, "").slice(0, field === "date" ? 8 : 4);
      formatted =
        field === "date"
          ? numbers.replace(/^(\d\d)(?=\d)/, "$1.").replace(/^(\d\d\.\d\d)(?=\d)/, "$1.")
          : numbers.replace(/^(\d\d)(?=\d)/, "$1:");
    }
    input.value = formatted;
    update(field, formatted);
  }
</script>

<div class="inputs">
  <div class="date">
    <input
      type="text"
      inputmode="numeric"
      placeholder="ДД.ММ.ГГГГ"
      aria-label={label + ", дата"}
      value={value.date}
      oninput={(e) => edit(e, "date")}
      maxlength="10"
      {disabled}
    />
    <input
      class="calendar"
      type="date"
      lang="ru"
      tabindex={-1}
      aria-hidden="true"
      bind:this={picker}
      value={value.date.split(".").reverse().join("-")}
      onchange={(e) => {
        if (e.currentTarget.value) update("date", e.currentTarget.value.split("-").reverse().join("."));
      }}
      {disabled}
    />
    <button
      type="button"
      title="Открыть календарь"
      aria-label={label + ", открыть календарь"}
      {disabled}
      onclick={() => picker.showPicker()}><Icon data={Calendar03Icon} size={19} strokeWidth={1.5} /></button
    >
  </div>
  <input
    class="time"
    type="text"
    placeholder="ЧЧ:ММ"
    aria-label={label + ", время"}
    maxlength="5"
    inputmode="numeric"
    {disabled}
    value={value.time}
    oninput={(e) => edit(e, "time")}
  />
</div>

<style>
  .inputs {
    display: flex;
    align-items: center;
    gap: 0.5rem;
    font-variant-numeric: tabular-nums;
  }
  input:disabled {
    background: var(--editor-surface);
    color: var(--muted);
    cursor: not-allowed;
  }
  .date {
    position: relative;
    width: 10.5rem;
  }
  .date input[type="text"] {
    padding: 0.5rem 2.5rem 0.5rem 0.625rem;
    font-size: 0.875rem;
  }
  .date .calendar {
    position: absolute;
    left: 0;
    bottom: 0;
    opacity: 0;
    width: 1px;
    height: 1px;
    min-height: 0;
    padding: 0;
    border: none;
    pointer-events: none;
  }
  .date button {
    position: absolute;
    right: 0.125rem;
    top: 50%;
    margin-top: -1.125rem;
    min-height: 2.25rem;
    width: 2.25rem;
    padding: 0;
    border: none;
    color: var(--muted);
  }
  input.time {
    width: 5rem;
    min-width: 4.5rem;
    text-align: center;
    padding: 0.5rem 0.375rem;
    font-size: 0.875rem;
  }
  @media (prefers-reduced-motion: no-preference) {
    .inputs {
      animation: show var(--motion-enter) both;
    }
    @keyframes show {
      from {
        opacity: 0;
        transform: translateX(-0.25rem);
      }
      to {
        opacity: 1;
        transform: none;
      }
    }
  }
</style>
