<script lang="ts">
  import { sessionGroup, type ScheduleItem } from "$lib/ts/schedule";
  let { session, url }: { session: ScheduleItem; url: string } = $props();
  const info = $derived(session.runtime);
</script>

{#if sessionGroup(session) === "past" || (info?.remainingAttempts === 0 && !info.activeAttemptId)}<a
    href={"/history?session=" + session.sessionId}>К результатам</a
  >
{:else}
  {#if info?.remainingAttempts != null}<small>Осталось попыток · {info.remainingAttempts}</small
    >{:else if session.maxAttempts}<small>Лимит попыток · {session.maxAttempts}</small>{/if}
  {#if info?.run && !info.admitted}<button onclick={() => document.getElementById("session-code")?.focus()}
      >Ввести код</button
    >
  {:else}<a class="button" class:primary={!!info?.activeAttemptId || !!info?.canStart} href={url}
      >{info?.activeAttemptId ? "Продолжить" : info?.canStart ? "Начать" : "Открыть"}</a
    >{/if}
{/if}
