<script lang="ts">
  import type { Session } from "$lib/ts/backend/sessions";

  let {
    session,
    status,
    label,
    connection
  }: {
    session: Session;
    status: string;
    label: string;
    connection: string;
  } = $props();
</script>

<header>
  <h1 tabindex="-1" id="active-session-title" title={session.name}>{session.name}</h1>
  <div class="state">
    <strong class:running={status === "Running"} class:paused={status === "Paused"} role="status">{label}</strong>
    {#if connection !== "idle"}
      <span class="connection" class:online={connection === "connected"} role="status">
        {connection === "connected"
          ? "Связь установлена"
          : connection === "connecting"
            ? "Подключаемся…"
            : "Связь потеряна. Переподключаемся…"}
      </span>
    {/if}
  </div>
</header>

<style>
  header,
  .state {
    display: flex;
    align-items: center;
    gap: 0.5rem 1rem;
    min-width: 0;
  }
  header {
    justify-content: space-between;
    padding-bottom: 0.75rem;
  }
  h1 {
    min-width: 0;
    font-size: clamp(1.5rem, 1.65vw, 1.75rem);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .state {
    flex: none;
    flex-wrap: wrap;
    font-size: 0.875rem;
  }
  strong {
    color: var(--primary);
    font-weight: 600;
  }
  .running {
    color: var(--success);
  }
  .paused {
    color: var(--warning);
  }
  .connection {
    display: inline-flex;
    align-items: center;
    gap: 0.5rem;
    color: var(--warning);
  }
  .connection::before {
    content: "";
    border-radius: 50%;
    width: 0.5rem;
    height: 0.5rem;
    background: currentColor;
  }
  .online {
    color: var(--muted);
  }
  .online::before {
    background: var(--success);
  }
  @media (max-width: 64rem) {
    header {
      align-items: flex-start;
      flex-direction: column;
    }
    h1 {
      max-width: 100%;
    }
  }

  @media (max-width: 64rem) {
    header {
      gap: 0.25rem;
      padding-bottom: 0.5rem;
    }
    h1 {
      font-size: 1.125rem;
    }
    .state {
      font-size: 0.8125rem;
      gap: 0.25rem 0.75rem;
    }
  }
</style>
