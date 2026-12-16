<script lang="ts">
  import type { PageProps } from "./$types";
  import { invalidateAll } from "$app/navigation";
  import LiveSession from "$lib/components/LiveSession.svelte";
  let { data }: PageProps = $props();
</script>

<svelte:head><title>{data.session.name} · tthack</title></svelte:head>

<LiveSession
  token={data.account.token}
  selected={data.session}
  teacher={data.account.user.role === "Teacher"}
  onSessionChange={() => void invalidateAll()}
/>
