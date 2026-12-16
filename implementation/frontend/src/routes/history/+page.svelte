<script lang="ts">
  import type { PageProps } from "./$types";
  import StudentHistory from "$lib/components/StudentHistory.svelte";
  let { data }: PageProps = $props();
</script>

{#if data.account}<StudentHistory token={data.account.token} />{/if}
