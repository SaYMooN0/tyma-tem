<script lang="ts">
  import { onMount } from "svelte";
  import { goto } from "$app/navigation";
  import CreateDraftDialog from "$lib/components/draft/CreateDraftDialog.svelte";
  import type { PageProps } from "./$types";
  let { data }: PageProps = $props();
  let dialog = $state<{ open: () => void }>();
  onMount(() => dialog?.open());
</script>

{#if data.account}<CreateDraftDialog
    bind:this={dialog}
    token={data.account.token}
    cancelled={() => void goto("/drafts", { replace: true })}
  />{/if}
