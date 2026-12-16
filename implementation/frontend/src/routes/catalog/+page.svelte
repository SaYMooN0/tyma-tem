<script lang="ts">
  import type { PageProps } from "./$types";
  import TestList from "$lib/components/TestList.svelte";
  let { data }: PageProps = $props();
</script>

<TestList {data} />
