<script lang="ts">
  let { data, size = 18, strokeWidth = 2 }: { data: string; size?: number; strokeWidth?: number } = $props();
</script>

<svg
  width={size}
  height={size}
  viewBox="0 0 24 24"
  fill="none"
  stroke="currentColor"
  stroke-width={strokeWidth}
  aria-hidden="true"
  focusable="false"><use href={"#" + data} /></svg
>
