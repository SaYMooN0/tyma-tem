<script lang="ts">
  import { getContext } from "svelte";
  import { protectedContent, shield } from "./session/protection";
  const protectedNow = getContext<(() => boolean) | undefined>(protectedContent);
  import type { Choice } from "$lib/ts/backend/questions";
  import ContentReader from "./content/ContentReader.svelte";
  import { hasContent } from "./content/types";
  let { option, token, attemptId, labelId }: { option: Choice; token: string; attemptId?: string; labelId?: string } =
    $props();
</script>

{#if option.block && hasContent(option.block)}
  {#key JSON.stringify(option.block)}
    {#if labelId && protectedNow?.()}
      <span class="visually-hidden" id={labelId} use:shield={{ text: option.text || "Вариант ответа" }}></span>
    {/if}
    <div id={protectedNow?.() ? undefined : labelId} class="choice">
      <ContentReader value={{ contentItems: [option.block] }} {token} {attemptId} />
    </div>
  {/key}
{:else if protectedNow?.()}
  <span id={labelId} use:shield={{ text: option.text || "Вариант ответа" }}></span>
{:else}
  <span id={labelId}>{option.text || "Вариант ответа"}</span>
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
