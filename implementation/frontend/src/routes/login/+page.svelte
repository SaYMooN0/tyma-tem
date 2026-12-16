<script lang="ts">
  import { page } from "$app/state";
  import { goto, replaceState } from "$app/navigation";
  import { onMount } from "svelte";
  import { nextPath } from "$lib/ts/account";
  import type { Identity } from "$lib/ts/backend/identity";
  import AuthForm from "$lib/components/AuthForm.svelte";

  const initialRole = page.url.searchParams.get("register");
  onMount(() => {
    if (!initialRole) return;
    const url = new URL(page.url.href);
    url.searchParams.delete("register");
    replaceState(url, page.state);
  });

  function enter(account: Identity) {
    sessionStorage.setItem("tthack.identity", JSON.stringify({ user: account.user, token: account.token }));
    return goto(nextPath(new URL(page.url.href), account), { replace: true, refreshAll: true });
  }
</script>

<AuthForm onidentity={enter} {initialRole} joining={page.url.searchParams.has("code")} />
