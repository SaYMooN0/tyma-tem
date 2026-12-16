<script lang="ts">
  import { untrack, type Snippet } from "svelte";
  import type { Attempt } from "$lib/ts/backend/test-taking";
  import Icon from "../Icon.svelte";
  import { ArrowLeft02Icon, ArrowRight02Icon, Tick02Icon, LockIcon } from "$lib/icons/ui";
  import { progressSteps, rememberAttempt, type Visits } from "./attempt-progress";

  let {
    children,
    incomplete,
    attempt,
    locked,
    busy,
    navigate,
    finish
  }: {
    children: Snippet;
    incomplete: boolean;
    attempt: Attempt;
    locked: boolean;
    busy: boolean;
    navigate: (index: number) => void;
    finish: () => void;
  } = $props();
  const key = untrack(() => "tthack.progress." + attempt.attemptId);
  function restore(): Visits {
    try {
      const stored: unknown = JSON.parse(sessionStorage.getItem(key) ?? "null");
      if (
        stored &&
        typeof stored === "object" &&
        Object.values(stored).every((state) => state === "answered" || state === "skipped")
      )
        return stored as Visits;
    } catch {}
    return {};
  }
  let visits = $state<Visits>(untrack(restore));
  let strip: HTMLDivElement;
  const managed = $derived(attempt.navigation === "SharedAndControlled");
  const forward = $derived(attempt.navigation === "OnlyForward");
  const index = $derived(attempt.currentPosition);
  const last = $derived(index + 1 === attempt.questionCount);
  const steps = $derived(progressSteps(attempt, visits));
  $effect(() => {
    const next = rememberAttempt(
      untrack(() => $state.snapshot(visits)),
      attempt
    );
    visits = next;
    try {
      sessionStorage.setItem(key, JSON.stringify(next));
    } catch {}
  });
  $effect(() => {
    const current = strip.children[index];
    if (current instanceof HTMLElement)
      strip.scrollLeft = current.offsetLeft - (strip.clientWidth - current.offsetWidth) / 2;
  });
</script>

<footer class="run-bar" aria-label="Ход прохождения" aria-busy={busy}>
  <div class="summary">
    <strong class="numeric">Вопрос {index + 1} из {attempt.questionCount}</strong>
    <small class="numeric">Отвечено {attempt.answeredCount} из {attempt.questionCount}</small>
  </div>
  <div class="steps" bind:this={strip}>
    {#each steps as step, i}
      <button
        class:answered={step.answered}
        class:skipped={step.skipped}
        aria-label={step.label}
        title={step.label}
        aria-current={step.current ? "step" : undefined}
        disabled={locked || !step.available}
        onclick={() => navigate(i)}
      >
        {i + 1}
        {#if step.answered}<Icon data={Tick02Icon} size={14} strokeWidth={3} />
        {:else if step.skipped}<span aria-hidden="true">–</span>
        {:else if !step.available && !step.current}<Icon data={LockIcon} size={13} />{/if}
      </button>
    {/each}
  </div>
  <div class="run-actions">
    {#if managed}{@render children()}
    {:else}
      {#if !forward}<button disabled={locked || index === 0} onclick={() => navigate(index - 1)}
          ><Icon data={ArrowLeft02Icon} />Назад</button
        >{/if}
      {#if !last}<button
          class="primary"
          disabled={locked || (forward && incomplete)}
          onclick={() => navigate(index + 1)}>Далее<Icon data={ArrowRight02Icon} /></button
        >{/if}
    {/if}
    <button
      class="finish"
      class:primary={last && !managed}
      disabled={locked || incomplete}
      title={incomplete ? "Завершите ответ или отмените изменения" : undefined}
      onclick={finish}>Сдать работу</button
    >
  </div>
</footer>

<style>
  .summary {
    display: grid;
    gap: 0.125rem;
  }
  .steps {
    position: relative;
    display: flex;
    gap: 0.375rem;
    min-width: 6rem;
    flex: 1;
    align-items: center;
    padding: 0.5rem;
    overflow-x: auto;
    scrollbar-width: thin;
  }
  .steps button {
    min-width: 2.5rem;
    flex: none;
    padding: 0.25rem 0.5rem;
    gap: 0.25rem;
    border-color: var(--border);
    font-variant-numeric: tabular-nums;
  }
  .steps button.answered {
    color: var(--success);
    background: color-mix(in srgb, var(--success) 7%, white);
    border-color: transparent;
  }
  .steps button.skipped {
    border-style: dashed;
    border-color: var(--warning);
    color: var(--warning);
  }
  .steps button[aria-current] {
    background: var(--primary);
    color: white;
    border-color: var(--primary);
    opacity: 1;
  }
  .finish:not(.primary) {
    border: 0;
    color: var(--muted);
    margin-left: 0.5rem;
  }
  .run-actions {
    margin-left: auto;
  }
  @media (width < 56rem) {
    .run-bar {
      gap: 0.25rem 0.625rem;
      padding-block: 0.375rem 0;
    }
    .summary {
      font-size: 0.875rem;
      gap: 0;
    }
    .summary small {
      font-size: 0.8125rem;
    }
    .steps {
      padding: 0.375rem;
      gap: 0.25rem;
    }
    .steps button {
      min-height: 2.5rem;
    }
    .run-bar .run-actions {
      gap: 0.375rem;
    }
    .run-actions button {
      padding-inline: 0.625rem;
      gap: 0.25rem;
    }
    .finish:not(.primary) {
      margin-left: 0;
    }
  }
  @media (width < 38rem) {
    .run-bar .run-actions {
      flex-basis: 100%;
      justify-content: space-between;
    }
    .run-actions button {
      flex: auto;
      padding-inline: 0.375rem;
    }
  }
  @media (width < 25rem) {
    .run-actions button :global(svg) {
      display: none;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .steps {
      scroll-behavior: smooth;
    }
  }
</style>
