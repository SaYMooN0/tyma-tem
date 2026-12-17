<script lang="ts">
  import type { PageProps } from "./$types";
  import ResultsDesk from "$lib/components/ResultsDesk.svelte";
  let { data }: PageProps = $props();
</script>

<svelte:head><title>Ведомость · {data.session.name} · tthack</title></svelte:head>

{#if data.account}<ResultsDesk token={data.account.token} sessionId={data.session.sessionId} />{/if}
