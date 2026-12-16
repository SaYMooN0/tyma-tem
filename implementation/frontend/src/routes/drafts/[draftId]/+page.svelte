<script lang="ts">
  import type { PageProps } from "./$types";
  import { goto } from "$app/navigation";
  import DraftEditor from "$lib/components/DraftEditor.svelte";
  let { data }: PageProps = $props();
</script>

{#key data.draft.draftTestId}<DraftEditor
    model={data.draft}
    token={data.account.token}
    bank={data.bank}
    assign={(id) => void goto("/sessions/new?testId=" + id)}
  />{/key}
