<script lang="ts">
  import { onDestroy, tick, untrack } from "svelte";
  import { failureText } from "../ts/backend-result";
  import { ApiTestTakingService } from "../ts/backend/test-taking";
  import { admissionRequest, type Invitation } from "../managed";
  import { Cancel01Icon } from "$lib/icons/ui";
  import Icon from "./Icon.svelte";

  interface Props {
    token: string;
    invitation?: Invitation;
    joined: (sessionId: string) => Promise<void>;
    dismissInvitation: () => Promise<void>;
  }
  let { token, invitation, joined, dismissInvitation }: Props = $props();
  let code = $state(untrack(() => invitation?.code ?? ""));
  let busy = $state(false);
  let error = $state<{ text: string; invalid: boolean }>();
  let input: HTMLInputElement;
  let disposed = false;

  onDestroy(() => {
    disposed = true;
  });

  async function showError(text: string, invalid = false) {
    error = { text, invalid };
    await tick();
    if (!disposed) {
      input.focus();
      if (invalid) input.select();
    }
  }

  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (busy) return;

    const request = admissionRequest(code, invitation);
    if (!request) return showError("Введите 6 цифр.", true);

    busy = true;
    error = undefined;
    try {
      // A new student's group membership can reach test-taking just after registration.
      // Poll the read endpoint first so that a valid link doesn't consume a wrong-code attempt.
      if (request.sessionId) {
        for (const delay of [150, 300, 600, 1000, 1500]) {
          const state = await ApiTestTakingService.runtime(fetch, token, request.sessionId);
          if (disposed) return;
          if (state.isOk || !state.errKey.endsWith("NotFound")) break;
          await new Promise((resolve) => setTimeout(resolve, delay));
          if (disposed) return;
        }
      }
      const result = await ApiTestTakingService.admit(fetch, token, request.code, request.sessionId);
      if (disposed) return;
      if (result.isOk) await joined(result.sessionId);
      else if (result.errKey === "InvalidJoinCode") await showError("Код неверный или нет доступа.", true);
      else if (result.errKey === "JoinCodeLimit") await showError("Повторите через минуту.");
      else if ("fetchErrCase" in result) await showError("Нет ответа. Повторите запрос.");
      else await showError(failureText(result));
    } finally {
      busy = false;
    }
  }
</script>

<form aria-label="Подключение по коду" aria-busy={busy} onsubmit={submit}>
  <div class="field">
    <input
      id="session-code"
      bind:this={input}
      bind:value={code}
      type="text"
      inputmode="numeric"
      autocomplete="off"
      placeholder="Код из 6 цифр"
      aria-label="Код преподавателя из 6 цифр"
      aria-describedby={error ? "join-error" : undefined}
      aria-invalid={error?.invalid}
      readonly={busy}
      oninput={() => (error = undefined)}
    />
    {#if invitation}
      <button
        type="button"
        class="clear"
        aria-label="Ввести другой код"
        title="Ввести другой код"
        disabled={busy}
        onclick={dismissInvitation}><Icon data={Cancel01Icon} /></button
      >
    {/if}
  </div>
  <button class="primary" disabled={busy}>{busy ? "Подключаем…" : "Подключиться"}</button>
  {#if error}<p id="join-error" class="field-error" role="alert">{error.text}</p>{/if}
</form>

<style>
  form {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 0.5rem;
  }
  .field {
    position: relative;
    width: 10rem;
    max-width: 100%;
  }
  #session-code {
    height: 2.625rem;
    font-variant-numeric: tabular-nums;
    letter-spacing: 0.125em;
  }
  #session-code::placeholder {
    color: var(--muted);
    letter-spacing: normal;
    opacity: 1;
  }
  .field:has(.clear) input {
    padding-right: 2.5rem;
  }
  .clear {
    position: absolute;
    top: 0.125rem;
    right: 0.125rem;
    width: 2.375rem;
    padding: 0;
    border: 0;
  }
  .primary {
    min-width: min(8.75rem, 100cqi);
    min-height: 2.625rem;
  }
  .field-error {
    max-width: 14rem;
    font-size: 0.875rem;
    text-wrap: balance;
    overflow-wrap: anywhere;
  }
  @container (width < 41rem) {
    form {
      width: min(34rem, 100cqi);
      padding-top: 0;
    }
  }
  @container (width < 34rem) {
    form {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto;

      max-width: 24rem;
    }
    .field {
      width: 100%;
    }
    .field-error {
      grid-column: 1 / -1;
      max-width: none;
      line-height: 1.25rem;
    }
  }
  @container (width >= 41rem) {
    .field-error {
      order: -1;
      max-width: min(14rem, 100cqi - 30rem);
      margin-right: 0.25rem;
      text-align: right;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    #session-code {
      transition: border-color var(--motion-color);
    }
    .field-error {
      animation: appear var(--motion-color);
    }
  }
  @keyframes appear {
    from {
      opacity: 0;
    }
  }
</style>
