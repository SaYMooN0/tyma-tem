<script lang="ts">
  import type { PageProps } from "./$types";
  import { page } from "$app/state";
  import Journal from "$lib/components/Journal.svelte";
  let { data }: PageProps = $props();
  const id = $derived(page.url.searchParams.get("attempt") ?? undefined);
  const overview = $derived.by(() => {
    const params = new URLSearchParams(page.url.search);
    params.delete("attempt");
    return page.url.pathname + (params.size ? "?" + params : "");
  });
</script>

<svelte:head><title>Журнал · {data.session.name} · tthack</title></svelte:head>

<section class="stack">
  <h1>{data.session.name}</h1>
  {#if id}<div class="line">
      <a href={overview}>Все участники</a>
    </div>{/if}
  {#key id}<Journal
      showReview
      monitoring={data.session.monitoringEnabled}
      catalog={data.catalog}
      token={data.account.token}
      sessionId={data.session.sessionId}
      attemptId={id}
    />{/key}
</section>
