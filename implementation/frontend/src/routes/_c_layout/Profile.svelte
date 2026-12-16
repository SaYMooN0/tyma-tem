<script lang="ts">
  import { tick } from "svelte";
  import { afterNavigate } from "$app/navigation";
  import { logout } from "$lib/ts/navigation";
  import type { User } from "$lib/ts/backend/identity";
  import Icon from "$lib/components/Icon.svelte";
  import { Logout03Icon, ProfileArrowsIcon } from "$lib/icons/ui";

  let { user }: { user: User } = $props();
  const name = $derived(
    [
      user.lastName,
      ...[user.firstName, user.middleName]
        .map((part) => part.trim()[0])
        .filter(Boolean)
        .map((initial) => initial + ".")
    ].join(" ")
  );
  let open = $state(false);
  let profile: HTMLDivElement;
  let trigger: HTMLButtonElement;
  let exit = $state<HTMLButtonElement>();
  afterNavigate(() => {
    open = false;
  });

  function dismiss(event: Event) {
    if (open && event.target instanceof Node && !profile.contains(event.target)) open = false;
  }
  function escape(event: KeyboardEvent) {
    if (open && event.key === "Escape") {
      open = false;
      trigger.focus();
    }
  }
  async function toggle() {
    open = !open;
    await tick();
    if (open) exit?.focus();
  }
  function signOut() {
    open = false;
    trigger.focus();
    void logout();
  }
</script>

<svelte:window onpointerdown={dismiss} onfocusin={dismiss} onkeydown={escape} />
<div class="profile" bind:this={profile}>
  <button class="trigger" bind:this={trigger} onclick={toggle} aria-expanded={open} aria-label={name} title={name}>
    <span class="name">{name}</span>
    <span class="arrows"><Icon data={ProfileArrowsIcon} size={20} strokeWidth={1.5} /></span>
  </button>
  {#if open}
    <div class="popover">
      <button bind:this={exit} onclick={signOut}><Icon data={Logout03Icon} size={20} strokeWidth={1.5} />Выйти</button>
    </div>
  {/if}
</div>

<style>
  .profile {
    position: relative;
    padding: 0.375rem 0.5rem;
    border-top: 1px solid var(--border);
  }
  .profile button {
    justify-content: start;
    width: 100%;
    min-height: 2.75rem;
    padding: 0 0.75rem;
    border: 0;
    color: inherit;
    font: inherit;
  }
  .profile button:hover {
    background: var(--nav-hover);
  }
  .profile .trigger {
    justify-content: space-between;
  }
  .name {
    overflow: hidden;
    white-space: nowrap;
    text-overflow: ellipsis;
  }
  .arrows {
    display: flex;
    transform: rotate(90deg);
  }
  .popover {
    position: absolute;
    bottom: calc(100% + 0.5rem);
    left: 0.5rem;
    right: 0.5rem;
    min-width: 10rem;
    padding: 0.375rem;
    border: 1px solid var(--border);
    border-radius: var(--radius-large);
    background: var(--surface);
    box-shadow: 0 0.25rem 1rem rgb(0 0 0 / 8%);
  }
</style>
