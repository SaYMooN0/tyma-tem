<script lang="ts">
  import { onMount } from "svelte";
  import type { TestContent } from "$lib/ts/backend/questions";
  import { CheckmarkCircle02Icon, OpenPreviewIcon, ArrowRight02Icon, ReloadIcon } from "$lib/icons/ui";
  import Icon from "../Icon.svelte";
  import Cover from "./Cover.svelte";
  import { modes } from "$lib/ts/schedule";
  import { displayDuration, fromContent } from "./main-form";
  import { corrections, issueCount, type Block, type Issue } from "./publication";
  import type { PublicationFlow } from "./publication-flow.svelte";

  let {
    content,
    token,
    publication,
    synchronizing,
    syncFailure,
    check,
    fillStructure,
    assign,
    fix
  }: {
    content: TestContent;
    token: string;
    publication: PublicationFlow;
    synchronizing: boolean;
    syncFailure?: { error: string; issues: Issue[] };
    check: () => Promise<void>;
    fillStructure: () => void;
    assign: (id: string) => void;
    fix: (block: Block) => void;
  } = $props();

  onMount(() => {
    void check();
    return () => {
      if (!publication.publishing) publication.cancel();
    };
  });

  const status = $derived.by(() => {
    if (synchronizing) return { stateName: "checking" as const };
    if (!syncFailure) return publication.state;
    if (syncFailure.issues.length) return { stateName: "blocked" as const, issues: syncFailure.issues };
    return { stateName: "failed" as const, error: syncFailure.error || "Не удалось сохранить черновик." };
  });
  const groups = $derived(status.stateName === "blocked" ? corrections(status.issues) : []);
  const count = $derived(groups.reduce((sum, group) => sum + group.targets.length, 0));
  let expanded = $state<string[]>([]);
  const managed = $derived(content.settings.navigation === "SharedAndControlled");
</script>

<section>
  <div class="summary">
    <div class="thumbnail"><Cover value={content.cover} {token} /></div>
    <div class="details">
      <h2>{content.name}</h2>
      <dl>
        <div>
          <dt>Вопросов в варианте</dt>
          <dd>{content.structure.length}</dd>
        </div>
        <div>
          <dt>Режим прохождения</dt>
          <dd>{modes[content.settings.navigation]}</dd>
        </div>
        <div>
          <dt>Время на попытку</dt>
          <dd>{managed ? "По вопросам" : displayDuration(fromContent(content))}</dd>
        </div>
      </dl>
    </div>
  </div>
  <div class="status" class:blocked={status.stateName === "blocked"} role="status">
    {#if status.stateName === "checking"}
      <h3>Проверяем тест…</h3>
      <p>Проверяем задания, структуру и настройки перед публикацией.</p>
    {:else if status.stateName === "publishing"}
      <h3>Публикуем тест…</h3>
      <p>Ждём подтверждения от сервера. Повторно отправлять тест не нужно.</p>
    {:else if status.stateName === "published"}
      <h3 class="ready"><Icon data={CheckmarkCircle02Icon} size={24} />Версия опубликована</h3>
      <p>Тест доступен в разделе «Мои тесты». Теперь его можно назначить студентам.</p>
    {:else if status.stateName === "stale"}
      <h3>Черновик изменился в другом окне</h3>
      <p>Откройте свежую редакцию и проверьте её перед публикацией.</p>
    {:else if status.stateName === "waiting"}
      <h3>Публикация пока не подтверждена</h3>
      <p>Проверьте статус, чтобы узнать, готова ли версия.</p>
    {:else if status.stateName === "blocked"}
      <h3>Публикация недоступна</h3>
      {#if !content.structure.length && content.questions.length && !syncFailure}
        <p>Вопросы есть в черновике, но ещё не включены в вариант. Для случайного выбора откройте «Структуру».</p>
        <button onclick={fillStructure}>Добавить все вопросы по порядку</button>
      {:else}
        <p>Исправьте {issueCount(count)}. При открытии вкладки «Публикация» тест проверится автоматически.</p>
      {/if}
    {:else if status.stateName === "ready" && !status.error}
      <h3 class="ready"><Icon data={CheckmarkCircle02Icon} size={24} />Тест готов к публикации</h3>
      <p>В предпросмотре можно пройти тест от лица студента. Пробная попытка не попадёт в ведомость.</p>
    {:else}
      <h3>{status.stateName === "ready" ? "Тест не опубликован" : "Проверка не завершена"}</h3>
    {/if}
  </div>
  {#if "error" in status && status.error}
    <p class="field-error" role="alert">{status.error}</p>
  {/if}
  {#if groups.length}
    <ul class="issues">
      {#each groups as group}
        {@const key = group.heading + "/" + group.message}
        {@const open = expanded.includes(key)}
        <li>
          <div class="problem">
            <small>{group.heading}{group.targets.length > 1 ? " · " + group.targets.length : ""}</small>
            <h4>{group.message}</h4>
          </div>
          <div class="targets">
            {#each group.targets.slice(0, open ? undefined : 8) as target}
              {@const label = target.position !== undefined ? "Позиция " + (target.position + 1) : target.title}
              <button
                class:numbered={group.targets.length > 1 && target.question !== undefined}
                aria-label={"Исправить · " + target.title + " · " + group.message}
                title={target.question !== undefined
                  ? (content.questions[target.question]?.content ?? undefined)
                  : undefined}
                onclick={() => fix(target)}
              >
                {#if group.targets.length > 1 && target.question !== undefined}
                  {target.question + 1}
                {:else}
                  {target.position === undefined && target.question === undefined ? "Исправить" : label}
                  <Icon data={ArrowRight02Icon} size={16} />
                {/if}
              </button>
            {/each}
            {#if group.targets.length > 8}
              <button
                class="more"
                aria-expanded={open}
                onclick={() => (expanded = open ? expanded.filter((k) => k !== key) : [...expanded, key])}
              >
                {open ? "Свернуть" : "Ещё " + (group.targets.length - 8)}
              </button>
            {/if}
          </div>
        </li>
      {/each}
    </ul>
  {/if}
  <div class="actions">
    {#if status.stateName === "published"}
      {@const id = status.version}
      <a class="button" href={"/tests/" + id}>Открыть тест</a>
      <button class="primary" onclick={() => assign(id)}>Назначить тест</button>
    {:else if status.stateName === "stale"}
      <button class="primary" onclick={() => window.location.reload()}
        ><Icon data={ReloadIcon} />Обновить страницу</button
      >
    {:else if status.stateName === "publishing" || status.stateName === "waiting"}
      <button class="primary" disabled={publication.publishing} onclick={check}
        ><Icon data={ReloadIcon} />{publication.publishing ? "Ожидаем подтверждения…" : "Проверить статус"}</button
      >
    {:else if status.stateName === "ready"}
      <a class="button" href={publication.previewLink}
        ><Icon data={OpenPreviewIcon} strokeWidth={1.5} />Открыть предпросмотр</a
      >
      <button class="primary" onclick={() => publication.publish(token)}>Опубликовать тест</button>
    {:else if status.stateName === "failed"}
      <button onclick={check}><Icon data={ReloadIcon} />Проверить ещё раз</button>
    {/if}
  </div>
</section>

<style>
  section {
    max-width: 62rem;
    padding: 2rem 0;
    overflow-wrap: anywhere;
    container-type: inline-size;
  }
  .summary,
  .actions,
  h3,
  li {
    display: flex;
    align-items: center;
    gap: 0.75rem;
  }
  .summary {
    gap: 1.5rem;
    padding-bottom: 1.75rem;
    border-bottom: 1px solid var(--border);
  }
  .thumbnail {
    flex: none;
    width: 12rem;
  }
  .details {
    min-width: 0;
  }
  h2 {
    font-size: 1.625rem;
  }
  dl {
    display: flex;
    flex-wrap: wrap;
    gap: 0.875rem 2rem;
    margin: 1.125rem 0 0;
  }
  dt {
    font-size: 0.875rem;
    color: var(--muted);
  }
  dd {
    margin: 0.25rem 0 0;
    font-weight: 550;
  }
  .status {
    margin: 1.75rem 0 0.75rem;
  }
  h3 {
    font-size: 1.25rem;
    margin-bottom: 0.5rem;
  }
  h4 {
    margin: 0 0 0.25rem;
    font-weight: 600;
  }
  .ready {
    color: var(--success);
  }
  .status p {
    color: var(--muted);
    max-width: 46rem;
  }
  .blocked {
    padding: 1.125rem 1.25rem;
    background: color-mix(in srgb, var(--danger) 6%, var(--surface));
    border-left: 0.25rem solid var(--danger);
    border-radius: var(--radius);
  }
  .blocked h3 {
    color: var(--danger);
  }
  .blocked p {
    max-width: none;
    color: var(--text);
  }
  .problem {
    flex: 1 1 17rem;
  }
  .problem small {
    color: var(--danger);
    font-weight: 550;
    display: block;
    margin-bottom: 0.3rem;
  }
  .targets {
    display: flex;
    flex-wrap: wrap;
    gap: 0.5rem;
    justify-content: flex-start;
    width: fit-content;
    max-width: 32rem;
  }
  .targets button {
    font-size: 0.875rem;
    min-height: 2.25rem;
    padding: 0.375rem 0.625rem;
  }
  .targets .numbered {
    min-width: 2.5rem;
    font-variant-numeric: tabular-nums;
  }
  .targets .more {
    border-color: transparent;
  }
  .issues {
    list-style: none;
    margin: 0;
    padding: 0;
  }
  li {
    flex-wrap: wrap;
    justify-content: space-between;
    padding: 1rem 0;
    border-bottom: 1px solid var(--border);
  }
  li button {
    flex: none;
  }
  .actions {
    flex-wrap: wrap;
    margin-top: 1.5rem;
  }
  @container (width < 50rem) {
    .thumbnail {
      width: 9rem;
    }
    .summary {
      gap: 1rem;
      align-items: flex-start;
    }
    dl {
      gap: 0.75rem 1rem;
    }
  }
</style>
