<script lang="ts">
  import { onMount, tick } from "svelte";
  import QRCode from "qrcode";

  interface Props {
    sessionId: string;
    code: string;
    compact: boolean;
    connected: number;
    status?: string;
  }
  let { sessionId, code, compact, connected, status }: Props = $props();
  let qr = $state("");
  let link = $state("");
  let notice = $state("");
  let linkInput = $state<HTMLInputElement>();

  onMount(() => {
    const url = new URL("/login", location.origin);
    url.searchParams.set("sessionId", sessionId);
    url.searchParams.set("code", code);
    link = url.href;
    void QRCode.toDataURL(link, { width: 1400, margin: 4, errorCorrectionLevel: "M" })
      .then((result) => (qr = result))
      .catch(() => {
        notice = "QR-код недоступен. Передайте студентам код или ссылку.";
      });
  });

  async function copy() {
    try {
      await navigator.clipboard.writeText(link);
      notice = "Ссылка скопирована";
    } catch {
      notice = "Скопируйте выделенную ссылку.";
      await tick();
      linkInput?.focus();
      linkInput?.select();
    }
  }
  let screen: HTMLDialogElement;
  let stage: HTMLDivElement;
  let full = false;

  async function show() {
    screen.showModal();
    // The full-window dialog remains usable if fullscreen is unavailable.
    try {
      await stage.requestFullscreen();
      full = true;
    } catch {
      full = false;
    }
  }

  function close() {
    if (document.fullscreenElement === stage) void document.exitFullscreen();
    screen.close();
  }
  function fullscreenChanged() {
    if (full && document.fullscreenElement !== stage) {
      full = false;
      screen.close();
    }
  }
</script>

<svelte:document onfullscreenchange={fullscreenChanged} />
{#if compact}
  <button type="button" aria-haspopup="dialog" onclick={show} class="compact" aria-label={"QR-код · " + code}
    ><span>QR<span class="suffix">-код</span> · {code}</span></button
  >
{:else}
  <div class="invitation">
    {#if qr}
      <button class="scan" onclick={show} aria-label="Увеличить QR-код" title="Увеличить QR-код">
        <img src={qr} alt="QR-код для подключения" />
      </button>
    {/if}
    <div class="details">
      <h2>Подключение к тесту</h2>
      <p>Отсканируйте QR-код или введите код в разделе «Сессии».</p>
      <strong class="code numeric">{code}</strong>
      <div class="line">
        <button type="button" onclick={show} aria-haspopup="dialog">На весь экран</button>
        <button type="button" onclick={copy} disabled={!link}>Скопировать ссылку</button>
      </div>
      {#if notice}<small role="status">{notice}</small>{/if}
      <input
        class:hide={notice !== "Скопируйте выделенную ссылку."}
        aria-label="Ссылка для студентов"
        bind:this={linkInput}
        value={link}
        readonly
      />
    </div>
  </div>
{/if}

<dialog bind:this={screen} aria-label="Подключение к тесту" oncancel={close}>
  <div class="stage" bind:this={stage}>
    <button class="exit" onclick={close}>Закрыть · Esc</button>
    {#if qr}<img src={qr} alt="QR-код для подключения к тесту" />{/if}
    <div>
      <h2>Подключение к тесту</h2>
      <p>Наведите камеру на QR-код или введите код в разделе «Сессии».</p>
      <strong class="code numeric">{code}</strong>
      <p>Подключились · <b>{connected}</b></p>
      {#if status}<p role="status">{status}</p>{/if}
    </div>
  </div>
</dialog>

<style>
  .invitation,
  .stage {
    display: flex;
    align-items: center;
    justify-content: center;
    gap: clamp(2rem, 4vw, 5rem);
    color: var(--text);
  }
  button {
    min-height: 2.625rem;
  }
  .invitation {
    flex-wrap: wrap;
    gap: 1.5rem clamp(2rem, 4vw, 5rem);
  }
  .details {
    max-width: min(28rem, 100%);
  }
  .details h2 {
    font-size: clamp(1.5rem, 2vw, 2.25rem);
  }
  .details p {
    font-size: 1.25rem;
    color: var(--muted);
    margin-top: 0.875rem;
  }
  .code {
    display: block;
    letter-spacing: 0.1em;
    line-height: 1.3;
    font-size: clamp(3rem, 5vw, 6rem);
    margin-block: 1rem;
  }
  .scan {
    padding: 0;
    border-color: transparent;
    max-width: 100%;
  }
  .scan img {
    width: min(32vw, 43vh, 32rem);
    max-width: 100%;
    image-rendering: pixelated;
  }
  .hide {
    display: none;
  }
  dialog {
    width: 100vw;
    height: 100dvh;
    max-width: none;
    max-height: none;
    inset: 0;
    padding: 0;
    border: 0;
    margin: 0;
  }
  .stage {
    width: 100%;
    height: 100%;
    padding: 2rem;
    gap: 3vw;
    background: var(--surface);
  }
  .stage > div {
    max-width: 43vw;
  }
  .stage h2 {
    font-size: min(3.2vw, 7vh);
  }
  .stage p {
    font-size: min(2vw, 5vh);
    margin-top: 1.25rem;
  }
  .stage .code {
    font-size: min(9vw, 20vh);
  }
  .stage img {
    width: min(46vw, 88vh);
    image-rendering: pixelated;
  }
  .exit {
    position: absolute;
    top: 1.25rem;
    right: 1.5rem;
  }

  @media (max-width: 64rem) {
    button {
      min-height: 2.5rem;
      padding: 0.375rem 0.5rem;
      font-size: 0.8125rem;
    }
    .compact .suffix {
      display: none;
    }
    .invitation {
      gap: 0.5rem;
      text-align: center;
    }
    .details h2 {
      font-size: 1.125rem;
    }
    .details p {
      font-size: 1rem;
      margin-top: 0.375rem;
    }
    .code {
      font-size: 2rem;
      margin-block: 0.5rem;
    }
    .line {
      justify-content: center;
      gap: 0.5rem;
    }
    .scan img {
      width: min(42vw, 24vh);
    }
  }
  @media (max-width: 36rem) {
    .stage {
      flex-direction: column;
      gap: 0.75rem;
      text-align: center;
      padding: 4rem 1rem 1rem;
      overflow: auto;
      justify-content: safe center;
    }
    .stage > div {
      max-width: 100%;
    }
    .stage img {
      width: min(75vw, 40vh);
    }
    .stage h2 {
      font-size: 1.25rem;
    }
    .stage p {
      font-size: 1rem;
      margin-top: 0.5rem;
    }
  }
</style>
