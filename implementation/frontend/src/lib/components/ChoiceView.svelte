<script lang="ts">
  import type { Choice } from "$lib/ts/backend/questions";
  import ContentReader from "./content/ContentReader.svelte";
  import { hasContent } from "./content/types";
  let { option, token, attemptId }: { option: Choice; token: string; attemptId?: string } = $props();
</script>

{#if option.block && hasContent(option.block)}
  {#key JSON.stringify(option.block)}
    <div class="choice"><ContentReader value={{ contentItems: [option.block] }} {token} {attemptId} /></div>
  {/key}
{:else}
  <span>{option.text || "Вариант ответа"}</span>
{/if}

<style>
  .choice {
    flex: 1;
    min-width: 0;
    max-width: 100%;
  }
  span {
    overflow-wrap: anywhere;
  }
</style>
