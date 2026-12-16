<script lang="ts">
  import { page } from "$app/state";
  import { invalidateAll } from "$app/navigation";
</script>

<h1>Не удалось открыть страницу</h1>
<p role="alert">{page.error?.message}</p>
<div class="line"><button onclick={() => invalidateAll()}>Повторить</button><a href="/">На главную</a></div>
