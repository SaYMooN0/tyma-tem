<script lang="ts">
  interface Props {
    page: number;
    pages: number;
    label: string;
    change: (page: number) => void;
    busy?: boolean;
  }
  let { page, pages, label, change, busy = false }: Props = $props();
</script>

{#if pages > 1}
  <nav class="line" aria-label={label}>
    <button type="button" disabled={busy || page === 1} onclick={() => change(page - 1)}>Назад</button>
    <span role="status">Страница {page} из {pages}</span>
    <button type="button" disabled={busy || page >= pages} onclick={() => change(page + 1)}>Далее</button>
  </nav>
{/if}
