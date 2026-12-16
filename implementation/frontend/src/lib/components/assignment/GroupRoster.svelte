<script lang="ts">
  import { tick } from "svelte";
  import { userLabel } from "$lib/api";
  import { ApiIdentityService as identity } from "$lib/ts/backend/identity";
  import Dialog from "../Dialog.svelte";
  import ParticipantSearch from "./ParticipantSearch.svelte";

  let { token }: { token: string } = $props();
  let dialog: Dialog;
  let group = $state("");

  export async function show(id: string) {
    group = id;
    await tick();
    dialog.open();
  }
</script>

<Dialog bind:this={dialog} label={"Состав группы " + group} onclose={() => (group = "")} width="38rem">
  {#if group}
    <ParticipantSearch
      id="roster-search"
      placeholder="Поиск по ФИО в группе"
      label={"Студенты " + group}
      empty="В группе пока нет студентов."
      pageSize={10}
      search={(query, page, size, signal) => identity.students(fetch, token, query, page, size, signal, group)}
      itemKey={(student) => student.userId}
    >
      {#snippet children(student)}
        <p class="break">{userLabel(student)}</p>
      {/snippet}
    </ParticipantSearch>
  {/if}
  {#snippet actions()}
    <button type="button" onclick={() => dialog.close()}>Закрыть</button>
  {/snippet}
</Dialog>

<style>
  p {
    padding: 0.625rem 0;
    font-size: 0.9375rem;
  }
</style>
