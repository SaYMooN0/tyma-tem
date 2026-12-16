<script lang="ts">
  import type { PageProps } from "./$types";
  import { goto } from "$app/navigation";
  import { fullDate, questionCount } from "$lib/ts/list-view";
  import { copyTest } from "$lib/ts/test-list";
  import { failureText } from "$lib/ts/backend-result";
  import { backTo, objectLink } from "$lib/ts/navigation";
  import ChoiceView from "$lib/components/ChoiceView.svelte";
  import ContentReader from "$lib/components/content/ContentReader.svelte";
  let { data }: PageProps = $props();
  let busy = $state(false),
    message = $state("");
  const content = $derived(data.version.content);
  const back = $derived(backTo(data.version.archived ? "/archive" : "/tests", "/catalog", "/tests", "/archive"));
  async function copy() {
    busy = true;
    message = "";
    try {
      const result = await copyTest(data.account.token, content);
      if (!result.isOk) {
        message = failureText(result);
        return;
      }
      await goto("/drafts/" + result.draftTestId);
    } finally {
      busy = false;
    }
  }
</script>

<section class="stack">
  <a href={back}>{back.startsWith("/catalog") ? "Каталог" : back.startsWith("/archive") ? "Архив" : "Мои тесты"}</a>
  <div class="spread">
    <h1>{content.name}</h1>
    <div class="line">
      <button onclick={copy} disabled={busy}>Копировать в черновик</button>{#if !data.version.archived}<a
          class="button primary"
          href={objectLink("/sessions/new?testId=" + data.id)}>Назначить тест</a
        >{/if}
    </div>
  </div>
  <p class="quiet">
    {data.version.archived ? "В архиве · " : ""}Опубликован {fullDate(new Date(data.version.publishedAt))} · {questionCount(
      content.questions.length
    )}
  </p>
  {#if message}<p role="alert" class="error">{message}</p>{/if}
  <ol class="rows">
    {#each content.questions as question, i (question.questionId)}<li class="stack">
        <h2>Вопрос {i + 1} · {question.maxPoints} балл.</h2>
        <ContentReader value={question} token={data.account.token} />
        {#if question.choices?.length}<ul>
            {#each question.choices as option}<li><ChoiceView {option} token={data.account.token} /></li>{/each}
          </ul>{/if}
      </li>{/each}
  </ol>
</section>
