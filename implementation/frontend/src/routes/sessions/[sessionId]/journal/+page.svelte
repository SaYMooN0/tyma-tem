<script lang="ts">
  import type { PageProps } from "./$types";
  import { page } from "$app/state";
  import Journal from "$lib/components/Journal.svelte";
  let { data }: PageProps = $props();
  const id = $derived(page.url.searchParams.get("attempt") ?? undefined);
</script>

<section class="stack">
  <h1>{data.session.name}</h1>
  {#if id}<div class="line">
      <a href={page.url.pathname}>Все участники</a>
    </div>{/if}
  {#key id}<Journal showReview token={data.account.token} sessionId={data.session.sessionId} attemptId={id} />{/key}
</section>
