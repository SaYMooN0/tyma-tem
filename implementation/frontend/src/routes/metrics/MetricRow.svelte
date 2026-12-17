<script lang="ts">
  import { untrack } from "svelte";
  import { publicationMetrics, submissionMetrics } from "$lib/ts/backend/metrics";
  import { failureText } from "$lib/ts/backend-result";
  import { duration, elapsed, type SubmissionMetric, type TestMetric } from "$lib/ts/metrics";

  type Metric = SubmissionMetric | TestMetric;
  let { item, token, saved }: { item: Metric; token: string; saved: (value: Metric) => void } = $props();
  const test = $derived("testVersionId" in item ? item : undefined);
  const title = $derived("testName" in item ? item.testName : item.sessionName);
  const date = $derived(new Date("publishedAt" in item ? item.publishedAt : item.closedAt));
  let pilot = $state(untrack(() => item.pilot));
  let minutes = $state(untrack(() => String(test?.baselineMinutes ?? "")));
  let pending = $state(false);
  let error = $state("");
  let confirmed = $state(false);
  const raw = $derived(minutes.trim().replace(",", "."));
  const baseline = $derived(raw === "" ? null : Number(raw));
  const invalid = $derived(raw !== "" && (!/^\d+([.]\d{1,2})?$/.test(raw) || !baseline || baseline > 525600));
  const changed = $derived(invalid || baseline !== (test?.baselineMinutes ?? null) || pilot !== item.pilot);

  async function save(event: SubmitEvent) {
    event.preventDefault();
    if (!changed || pending || invalid) return;
    pending = true;
    error = "";
    try {
      const result =
        "testVersionId" in item
          ? await publicationMetrics.update(fetch, token, item.testVersionId, { pilot, baselineMinutes: baseline })
          : await submissionMetrics.update(fetch, token, item.sessionId, { pilot });
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      confirmed = true;
      saved("testVersionId" in item ? { ...item, pilot, baselineMinutes: baseline } : { ...item, pilot });
    } finally {
      pending = false;
    }
  }
</script>

<form aria-label={title} onsubmit={save} novalidate>
  <div class="name">
    <strong>{title}</strong>
    <small>
      {date.toLocaleString("ru", { dateStyle: "short", timeStyle: "short" })} ·
      {#if "testVersionId" in item}
        Из банка {item.bankCount} из {item.questionCount} · {item.assignedAt
          ? duration(elapsed(item))
          : "Группе ещё не назначен"}
      {:else}
        Сдали {item.accepted} из {item.started}
      {/if}
    </small>
  </div>
  {#if test}
    <label class="minutes">
      Прежнее время, мин
      <input
        type="text"
        inputmode="decimal"
        placeholder="Нет замера"
        aria-label={"Прежнее время в минутах · " + title}
        aria-invalid={invalid}
        bind:value={minutes}
        disabled={pending}
        oninput={() => (error = "")}
      />
    </label>
  {/if}
  <label class="pilot">
    <input
      type="checkbox"
      bind:checked={pilot}
      disabled={pending}
      aria-label={"Включить в пилот · " + title}
      onchange={() => (error = "")}
    />
    В пилоте
  </label>
  <button class:primary={changed} disabled={!changed || invalid || pending}>
    {pending ? "Сохраняем…" : error ? "Повторить" : confirmed && !changed ? "Сохранено" : "Сохранить"}
  </button>
  {#if invalid}
    <small class="field-error" role="alert">Укажите от 0,01 до 525 600 минут, не более двух знаков после запятой.</small
    >
  {:else if error}
    <small class="field-error" role="alert">{error}</small>
  {/if}
  <span class="visually-hidden" role="status">{confirmed && !changed ? "Сохранено" : ""}</span>
</form>

<style>
  form,
  .pilot {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.75rem;
  }
  form {
    padding-block: 0.875rem;
    border-bottom: 1px solid var(--border);
  }
  .name {
    flex: 1 1 15rem;
    display: grid;
    gap: 0.25rem;
    overflow-wrap: anywhere;
    min-width: 0;
  }
  .pilot {
    gap: 0.5rem;
    cursor: pointer;
    min-height: 2.5rem;
  }
  .minutes {
    width: 10.5rem;
  }
  button {
    min-width: 7.5rem;
  }
  .field-error {
    width: 100%;
  }
  @container (width < 44rem) {
    .name {
      flex-basis: 100%;
    }
    .minutes {
      flex: 1 1 10rem;
    }
  }
  @container (width < 27rem) {
    .minutes {
      flex-basis: 100%;
    }
    button {
      margin-left: auto;
    }
  }
</style>
