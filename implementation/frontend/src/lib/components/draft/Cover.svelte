<script lang="ts">
  import type { Cover, Preset } from "$lib/ts/backend/questions";
  import { ApiTestsCreationService as drafts } from "$lib/ts/backend/tests-creation";
  let { value, token, file }: { value?: Cover | null; token: string; file?: File } = $props();
  const colors = {
    hills: "#307466",
    orbit: "#365b9d",
    waves: "#62538f",
    steps: "#a45836",
    arches: "#245f71",
    prism: "#694d70",
    diamonds: "#894358"
  } satisfies Record<Preset, string>;
  const preset = $derived(value?.preset ?? "hills");
  let url = $state("");
  let error = $state(false);
  $effect(() => {
    const key = value?.file?.objectKey;
    url = "";
    error = false;
    if (file) {
      const local = URL.createObjectURL(file);
      url = local;
      return () => URL.revokeObjectURL(local);
    }
    if (!key) return;
    const controller = new AbortController();
    let local = "";
    void drafts
      .download(fetch, token, key, controller.signal)
      .then((blob) => {
        if (controller.signal.aborted) return;
        if (blob) url = local = URL.createObjectURL(blob);
        else error = true;
      })
      .catch(() => {
        if (!controller.signal.aborted) error = true;
      });
    return () => {
      controller.abort();
      if (local) URL.revokeObjectURL(local);
    };
  });
</script>

<div class="art" style:background={file || value?.file ? "var(--editor-surface)" : colors[preset]}>
  {#if file || value?.file}
    {#if url}<img src={url} alt="Обложка теста" />{:else}<span role="status"
        >{error ? "Обложка недоступна" : "Загрузка…"}</span
      >{/if}
  {:else}
    <svg viewBox="0 0 640 400" fill="currentColor" aria-hidden="true">
      {#if preset === "hills"}
        <circle cx="542" cy="68" r="151" opacity=".14" />
        <path d="M-112 400 140 74 395 400Z" opacity=".21" /><path d="M280 400 490 142 694 400Z" opacity=".23" />
      {:else if preset === "orbit"}
        <g fill="none" stroke="currentColor" stroke-width="46"
          ><circle cx="550" cy="315" r="213" opacity=".18" /><circle cx="550" cy="315" r="137" opacity=".28" /><circle
            cx="30"
            cy="-35"
            r="185"
            opacity=".21"
          /></g
        >
        <circle cx="160" cy="103" r="31" opacity=".38" />
      {:else if preset === "waves"}
        <path d="M0 204Q155 98 313 246T640 176V400H0Z" opacity=".18" />
        <path d="M0 264Q155 380 333 250T640 313V400H0Z" opacity=".2" />
        <circle cx="455" cy="94" r="60" opacity=".17" />
      {:else if preset === "steps"}
        <path d="M0 85H120V175H240V265H360V355H480V400H0Z" opacity=".24" />
        <path d="M640 310H520V220H400V130H280V40H160V0H640Z" opacity=".15" />
      {:else if preset === "arches"}
        {#each [0, 1, 2, 3] as i}<path
            d="M0 400V200a150 150 0 0 1 300 0v200Z"
            opacity=".13"
            transform={"translate(" + (i * 150 - 55) + " " + (i % 2) * 90 + ")"}
          />{/each}
      {:else if preset === "diamonds"}
        <path d="M-65 200 185 -50 435 200 185 450Z" opacity=".16" />
        <path d="M213 200 396 17 579 200 396 383Z" opacity=".24" />
        <path d="M448 200 663 -15 878 200 663 415Z" opacity=".15" />
      {:else}
        <path d="M0 0H415L90 400H0Z" opacity=".18" /><path d="M640 0H415L90 400H340Z" opacity=".12" /><path
          d="M160 400 490 80 694 400Z"
          opacity=".16"
        />
      {/if}
    </svg>
  {/if}
</div>

<style>
  .art {
    position: relative;
    display: grid;
    place-items: center;
    aspect-ratio: 8/5;
    width: 100%;
    overflow: hidden;
    color: white;
    border-radius: var(--radius-large);
  }
  svg,
  img {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    object-fit: contain;
  }
  span {
    color: var(--muted);
    font-size: 0.875rem;
  }
</style>
