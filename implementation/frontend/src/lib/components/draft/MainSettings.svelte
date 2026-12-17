<script lang="ts">
  import { tick } from "svelte";
  import Segmented from "../Segmented.svelte";
  import Switch from "../Switch.svelte";
  import SettingHint from "../SettingHint.svelte";
  import CoverPicker from "./CoverPicker.svelte";
  import DurationField from "../DurationField.svelte";
  import ListMenu from "../ListMenu.svelte";
  import { navigationOptions } from "./modes";
  import {
    answerOptions,
    resultOptions,
    labels,
    usesDate,
    localDate,
    formErrors,
    durationError,
    type MainForm
  } from "./main-form";
  import type { TabChanges } from "$lib/ts/tab-changes.svelte";

  let {
    changes,
    token,
    serverErrors = {}
  }: {
    changes: TabChanges<MainForm, keyof MainForm>;
    token: string;
    serverErrors?: Partial<Record<keyof MainForm, string>>;
  } = $props();

  let settings: HTMLFieldSetElement;
  const form = $derived(changes.value);
  const errors = $derived({ ...serverErrors, ...formErrors(form) });
  const managed = $derived(form.navigation === "SharedAndControlled");
  const timed = $derived(!managed && form.duration.enabled);
  const navigationError = $derived(
    errors.navigation ? "navigation-error" : managed && errors.duration ? "duration-error" : undefined
  );
  const modes = navigationOptions.map((option) => ({ ...option, key: option.value }));
  const modeDescriptions = {
    FreeNavigation: "Студент может отвечать на вопросы в любом порядке.",
    OnlyForward: "Вопросы идут по порядку. Вернуться к предыдущему нельзя.",
    SharedAndControlled: "Преподаватель открывает вопросы для группы и управляет временем."
  };

  const visibilityFields = [
    {
      key: "resultVisibility",
      options: resultOptions,
      dateLabel: "Дата показа оценок",
      hint: "Определяет, когда студент увидит оценку за свою работу. Время указано по вашему часовому поясу."
    },
    {
      key: "correctAnswersVisibility",
      options: answerOptions,
      dateLabel: "Дата показа правильных ответов",
      hint: "Студент увидит эталонные ответы и пояснения в выбранный момент. Время указано по вашему часовому поясу."
    }
  ] as const;

  // The save panel takes space from the scroll area on the first edit.
  $effect(() => {
    if (!changes.dirty) return;
    changes.error;
    const field = document.activeElement;
    if (field && settings.contains(field))
      (field.closest(".options") ?? field).scrollIntoView({ block: "nearest", inline: "nearest" });
  });

  export function focusField(path: string) {
    const visibility = visibilityFields.find(({ key }) => path.includes(key));
    if (visibility) {
      const group = settings.querySelector<HTMLElement>('[data-setting="' + visibility.key + '"]');
      const control =
        group?.querySelector<HTMLInputElement>("input.date") ?? group?.querySelector<HTMLInputElement>("input:checked");
      control?.focus();
      return;
    }
    const selector =
      path === "name"
        ? "#test-name"
        : path.startsWith("cover")
          ? ".cover button"
          : path.includes("Duration")
            ? timed
              ? ".timer input"
              : ".timer button:enabled"
            : "#navigation";
    settings.querySelector<HTMLElement>(selector)?.focus();
  }

  export async function focusFirstError() {
    await tick();
    const field = settings?.querySelector<HTMLElement>(':is([aria-invalid="true"], [data-invalid="true"]):enabled');
    field?.focus({ preventScroll: true });
    field?.scrollIntoView({ block: "center", inline: "nearest" });
  }
</script>

{#snippet fieldError(key: keyof MainForm)}
  {#if errors[key]}
    <span class="field-error" id={key + "-error"}>{errors[key]}</span>
  {/if}
{/snippet}

{#snippet date(key: "resultVisibility" | "correctAnswersVisibility", label: string)}
  {#if usesDate(form[key])}
    <input
      class="date"
      type="datetime-local"
      aria-label={label}
      aria-invalid={!!errors[key]}
      aria-describedby={errors[key] ? key + "-error" : undefined}
      min="0001-01-01T00:00"
      max="9999-12-31T23:59"
      value={localDate(form[key].at)}
      oninput={(e) => {
        const input = e.currentTarget;
        form[key].at = input.value && input.validity.valid ? new Date(input.value).toISOString() : null;
      }}
    />
  {/if}
{/snippet}

<fieldset class="main" bind:this={settings} aria-label="Основные настройки">
  <div class="overview">
    <section>
      <h2>О тесте</h2>
      <div class="field">
        <label for="test-name">{labels.name}</label>
        <input
          id="test-name"
          placeholder="Введите название"
          maxlength="200"
          bind:value={form.name}
          aria-invalid={!!errors.name}
          aria-describedby={errors.name ? "name-error" : undefined}
        />
        {@render fieldError("name")}
      </div>
    </section>
    <div class="cover">
      <CoverPicker bind:value={form.cover} saved={changes.saved.cover} {token} error={errors.cover} />
    </div>

    <section class="passing">
      <h2>Прохождение</h2>
      <div class="field">
        <label for="navigation">{labels.navigation}</label>
        <div class="mode">
          <ListMenu
            label={labels.navigation}
            field={{
              id: "navigation",
              invalid: !!navigationError,
              description: navigationError ? "navigation-description " + navigationError : "navigation-description"
            }}
            options={modes}
            selected={modes.find((option) => option.value === form.navigation)}
            onpick={(option) => (form.navigation = option.value)}
          />
          <p id="navigation-description" class="quiet">{modeDescriptions[form.navigation]}</p>
        </div>
        {@render fieldError("navigation")}
      </div>

      <div class="switch-field">
        <div class="timer">
          <div class="line-control">
            <Switch
              stable
              label="Ограничить время на попытку"
              bind:checked={() => timed, (enabled) => (form.duration.enabled = enabled)}
              disabled={managed}
              errorId={!timed && errors.duration ? "duration-error" : undefined}
            />
            <SettingHint
              label={labels.duration}
              text={managed
                ? "Задайте время на вкладке «Вопросы» или для группы вопросов в «Структуре»."
                : "Отсчёт начинается, когда студент открывает попытку. По истечении времени ответы сдаются автоматически."}
            />
          </div>
          {#if managed}
            <small>Время задаётся для каждого вопроса</small>
          {:else if timed}
            <DurationField
              bind:value={form.duration}
              errorId={errors.duration ? "duration-error" : undefined}
              invalidPart={durationError(form)?.part}
            />
          {/if}
        </div>
        {@render fieldError("duration")}
      </div>
      <div class="switch-field">
        <div class="line-control">
          <Switch
            stable
            label="Разрешить менять ответы"
            bind:checked={form.allowAnswerEditing}
            errorId={errors.allowAnswerEditing ? "allowAnswerEditing-error" : undefined}
          />
          <SettingHint
            label={labels.allowAnswerEditing}
            text="Студент может изменить сохранённый ответ, пока вопрос доступен и попытка не завершена."
          />
        </div>
        {@render fieldError("allowAnswerEditing")}
      </div>
      <div class="switch-field">
        <div class="line-control">
          <Switch stable label={labels.blockSuspiciousActions} bind:checked={form.blockSuspiciousActions} />
          <SettingHint
            label={labels.blockSuspiciousActions}
            text="Во время попытки на всей странице блокируются копирование, вырезание, вставка, контекстное меню и доступные странице сочетания клавиш для вызова DevTools и создания скриншотов. Браузер и ОС могут перехватить клавиши раньше. Запретить системные снимки экрана, съёмку камерой и открытие DevTools через меню браузера сайт не может."
          />
        </div>
      </div>
    </section>
  </div>

  <section class="results">
    <h2>Результаты</h2>
    {#each visibilityFields as { key, options, dateLabel, hint } (key)}
      <div class="field" data-setting={key}>
        <div class="caption">
          {labels[key]}<SettingHint label={labels[key]} text={hint} />
          {@render fieldError(key)}
        </div>
        <div class="options">
          <Segmented
            divided
            label={labels[key]}
            {options}
            bind:value={form[key].mode}
            errorId={!usesDate(form[key]) && errors[key] ? key + "-error" : undefined}
          />
          {@render date(key, dateLabel)}
        </div>
      </div>
    {/each}
  </section>
</fieldset>

<style>
  .main {
    container-type: inline-size;
    padding: 1.75rem 0;
  }
  .overview {
    display: grid;
    grid-template-columns: minmax(0, 1fr) min(38%, 29rem);
    grid-template-rows: auto 1fr;
    align-items: start;
    gap: 1.75rem clamp(1.5rem, 4vw, 4rem);
  }
  .cover {
    grid-area: 1 / 2 / 3;
    min-width: 0;
  }
  section,
  .field,
  .switch-field {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 1rem;
  }
  .field,
  .switch-field {
    gap: 0.5rem;
  }
  .results {
    margin-top: 1.75rem;
  }
  h2 {
    font-size: 1.375rem;
  }
  .caption,
  .line-control,
  .timer {
    display: flex;
    align-items: center;
  }
  .caption,
  .line-control {
    gap: 0.375rem;
  }
  .caption,
  .field > label {
    font-size: 1rem;
    font-weight: 550;
  }
  .mode,
  .options {
    display: grid;
    grid-template-columns: 17.5rem minmax(0, 26rem);
    gap: 0.5rem 1rem;
    align-items: center;
  }
  .mode p {
    display: grid;
    align-items: center;
    min-height: 2lh;
  }
  input {
    min-height: 2.75rem;
  }
  .timer {
    gap: 0.5rem 1rem;
    flex-wrap: wrap;
  }
  .timer > small {
    flex: 1;
    line-height: 1.4;
  }
  .options {
    scroll-margin-block: 1rem;
    grid-template-columns: minmax(0, 30rem) 15.5rem;
  }
  input.date {
    font-size: 0.875rem;
    font-variant-numeric: tabular-nums;
  }
  .field-error {
    color: var(--danger);
    font-size: 0.875rem;
    font-weight: 450;
    overflow-wrap: anywhere;
  }
  .caption .field-error {
    margin-left: 0.5rem;
  }
  input:hover {
    border-color: var(--primary);
  }
  input[aria-invalid="true"] {
    border-color: var(--danger);
  }
  @media (prefers-reduced-motion: no-preference) {
    input {
      transition: border-color var(--motion-color);
    }
  }
  @container (width < 55rem) {
    .overview {
      grid-template-rows: auto auto 1fr;
      row-gap: 1rem;
    }
    .cover {
      grid-row: 1 / 4;
    }
    .passing {
      display: contents;
    }
    .passing h2 {
      margin-top: 0.75rem;
    }
    .mode {
      grid-template-columns: minmax(0, 1fr);
    }
    .switch-field {
      grid-column: 1 / -1;
    }
  }
  @container (width < 42rem) {
    .options {
      grid-template-columns: minmax(0, 1fr) 14.5rem;
      column-gap: 0.625rem;
    }
    input.date {
      padding-inline: 0.375rem;
    }
  }
</style>
