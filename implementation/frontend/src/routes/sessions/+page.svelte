<script lang="ts">
  import type { PageProps } from "./$types";
  import Schedule from "$lib/components/Schedule.svelte";
  let { data }: PageProps = $props();
</script>

<Schedule {data} />
