<script lang="ts">
  import { goto } from "$app/navigation";
  import { tick } from "svelte";
  import Dialog from "$lib/components/Dialog.svelte";
  import Icon from "$lib/components/Icon.svelte";
  import { Cancel01Icon } from "$lib/icons/ui";
  import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
  import { failureText } from "$lib/ts/backend-result";

  let { token, cancelled }: { token: string; cancelled?: () => void } = $props();
  let dialog: { open: () => void; close: () => void };
  const id = $props.id();
  let input: HTMLInputElement;
  let name = $state("");
  let error = $state("");
  let busy = $state(false);
  let created = false;

  export function open() {
    name = "";
    error = "";
    created = false;
    dialog.open();
    void tick().then(() => input?.focus());
  }
  function close() {
    if (!busy) dialog.close();
  }
  async function create(importing = false) {
    if (busy) return;
    const validName = name.trim();
    if (!validName || validName.length > 200) {
      error = "Введите название теста от 1 до 200 символов.";
      await tick();
      input?.focus();
      return;
    }
    busy = true;
    error = "";
    try {
      const result = await drafts.create(fetch, token, validName);
      if (!result.isOk) {
        error = failureText(result);
        return;
      }
      created = true;
      dialog.close();
      await goto("/drafts/" + result.draftTestId + (importing ? "?tab=questions&import=json" : ""));
    } catch {
      error = "Не удалось создать тест. Повторите попытку.";
    } finally {
      busy = false;
    }
  }
</script>

<Dialog
  bind:this={dialog}
  label="Создать тест"
  blocked={busy}
  onclose={() => {
    if (!created) cancelled?.();
  }}
>
  <form
    class="stack"
    onsubmit={(event) => {
      event.preventDefault();
      void create();
    }}
  >
    <div class="spread">
      <h2>Название теста</h2>
      <button type="button" aria-label="Закрыть" title="Закрыть" disabled={busy} onclick={close}
        ><Icon data={Cancel01Icon} size={20} /></button
      >
    </div>
    <label for={id}>Введите название теста</label>
    <input
      {id}
      bind:this={input}
      bind:value={name}
      maxlength="200"
      aria-invalid={!!error}
      aria-describedby={error ? id + "-error" : undefined}
      oninput={() => (error = "")}
    />
    {#if error}<p id={id + "-error"} role="alert" class="error">{error}</p>{/if}
    <div class="line actions">
      <button type="button" disabled={busy} onclick={close}>Отмена</button>
      <button type="button" disabled={busy} onclick={() => create(true)}>Импорт JSON</button>
      <button class="primary" type="submit" disabled={busy}>{busy ? "Создаём…" : "Создать тест"}</button>
    </div>
  </form>
</Dialog>

<style>
  .actions {
    flex-wrap: wrap;
    justify-content: flex-end;
  }
</style>
