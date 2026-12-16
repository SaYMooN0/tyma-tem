<script lang="ts">
  import { untrack } from "svelte";
  import DurationField from "../DurationField.svelte";
  import SettingHint from "../SettingHint.svelte";
  import Switch from "../Switch.svelte";
  import { timerSeconds, timerValue } from "./questions";

  let {
    value = $bindable(),
    hint,
    label = "Ограничить время",
    disabledValue = null,
    inherited = false
  }: {
    value?: number | null;
    hint: string;
    label?: string;
    disabledValue?: number | null;
    inherited?: boolean;
  } = $props();
  const id = $props.id();
  let time = $state(untrack(() => timerValue(value == null || value === disabledValue ? 60 : value)));
  const enabled = $derived(value != null && value !== disabledValue);
  const legacy = $derived(enabled && value != null && value > 86400 && (disabledValue === null || inherited));
  const invalid = $derived(enabled && !legacy && !timerSeconds(time));
  function update(next: typeof time) {
    time = next;
    // Keep an invalid edit distinct from an explicitly disabled timer.
    value = timerSeconds(next) ?? -1;
  }
</script>

<div class="timer">
  <div class="caption">
    <Switch
      stable
      {label}
      bind:checked={
        () => enabled, (on) => (on ? update(timerSeconds(time) ? time : timerValue(60)) : (value = disabledValue))
      }
    />
    <SettingHint {label} text={hint} />
  </div>
  {#if enabled}
    <DurationField bind:value={() => time, update} errorId={invalid ? id : undefined} />
    {#if invalid}
      <small role="alert" class="field-error" {id}>От 1 с до 24 ч. Секунды от 0 до 59.</small>
    {:else if legacy}
      <small>Задано ранее. Новый лимит до 24 ч.</small>
    {/if}
  {/if}
</div>

<style>
  .timer,
  .caption {
    display: flex;
    align-items: center;
    gap: 0.375rem;
  }
  .timer {
    position: relative;
    gap: 0.75rem;
    flex-wrap: wrap;
  }
  small {
    max-width: 16rem;
    font-size: 0.8125rem;
    white-space: normal;
  }
</style>
