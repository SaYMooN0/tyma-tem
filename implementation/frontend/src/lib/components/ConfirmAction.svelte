<script lang="ts">
  import Dialog from "./Dialog.svelte";

  type Action = { title: string; message: string; accept: string; danger?: boolean };
  let dialog: Dialog;
  let action = $state<Action>();
  let resolve: ((accepted: boolean) => void) | undefined;

  export function ask(next: Action) {
    if (resolve) return Promise.resolve(false);
    action = next;
    dialog.open();
    return new Promise<boolean>((done) => (resolve = done));
  }

  function finish(accepted: boolean) {
    // The native close event may arrive after navigation has destroyed the dialog.
    const done = resolve;
    if (!done) return;
    resolve = undefined;
    dialog?.close();
    done(accepted);
  }
</script>

<Dialog
  bind:this={dialog}
  label={action?.title ?? "Подтверждение"}
  onclose={() => {
    if (!dialog?.isOpen()) finish(false);
  }}
>
  <p>{action?.message}</p>
  {#snippet actions()}
    <button type="button" onclick={() => finish(false)}>Вернуться</button>
    <button type="button" class:primary={!action?.danger} class:danger={action?.danger} onclick={() => finish(true)}
      >{action?.accept}</button
    >
  {/snippet}
</Dialog>
