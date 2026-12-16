<script lang="ts">
  import Cover from "./Cover.svelte";
  import { isFile, type CoverChoice } from "./main-form";
  let { value, token }: { value: CoverChoice; token: string } = $props();
</script>

{#if isFile(value)}
  <Cover file={value} {token} />
{:else}
  <Cover {value} {token} />
{/if}
