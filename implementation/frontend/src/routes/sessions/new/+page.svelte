<script lang="ts">
  import type { PageProps } from "./$types";
  import AssignmentForm from "$lib/components/AssignmentForm.svelte";
  let { data }: PageProps = $props();
</script>

<AssignmentForm token={data.account.token} tests={data.tests} initialId={data.initialId} />
