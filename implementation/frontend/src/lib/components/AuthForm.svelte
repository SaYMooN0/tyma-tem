<script lang="ts">
  import { tick, untrack } from "svelte";
  import { ArrowLeft02Icon, GroupIcon, LockIcon, TeacherCodeIcon, UserIcon } from "$lib/icons/ui";
  import { credentialErrors, formatGroup } from "$lib/ts/auth";
  import { failureText, type Failure } from "$lib/ts/backend-result";
  import { ApiIdentityService, type Identity } from "$lib/ts/backend/identity";
  import AuthField from "./AuthField.svelte";
  import Icon from "./Icon.svelte";

  interface Props {
    onidentity: (session: Identity) => Promise<void>;
    joining: boolean;
    initialRole: string | null;
  }

  type Step = "login" | "credentials" | "profile";
  let { onidentity, joining, initialRole }: Props = $props();
  const role = untrack(() => initialRole);
  let step = $state<Step>(role === "student" || role === "teacher" ? "credentials" : "login");
  let teacher = $state(role === "teacher");
  let saving = $state(false);
  let form: HTMLFormElement;
  const values = $state({
    login: "",
    password: "",
    lastName: "",
    firstName: "",
    middleName: "",
    groupId: "",
    teacherSecretCode: ""
  });
  type Field = keyof typeof values;
  let errors = $state<Partial<Record<Field, string>>>({});
  let error = $state("");
  const registering = $derived(step !== "login");
  const submitLabel = $derived(
    step === "login" ? "Войти" : step === "credentials" ? "Продолжить" : "Зарегистрироваться"
  );

  function focusFirst() {
    const invalid = form.querySelector<HTMLInputElement>('input[aria-invalid="true"]');
    (invalid ?? form.querySelector<HTMLInputElement>("input"))?.focus();
  }

  async function changeStep(next: Step) {
    step = next;
    error = "";
    errors = {};
    await tick();
    focusFirst();
  }

  function edit(event: Event) {
    if (!(event.target instanceof HTMLInputElement)) return;
    error = "";
    if (event.target.name === "role") {
      delete errors.groupId;
      delete errors.teacherSecretCode;
    } else {
      delete errors[event.target.name as Field];
    }
  }

  function validate() {
    const { login, password, lastName, firstName, middleName, groupId, teacherSecretCode } = values;
    if (step !== "profile") {
      errors = credentialErrors(login, password, registering);
    } else {
      errors = {};
      if (!lastName.trim()) errors.lastName = "Введите фамилию";
      if (!firstName.trim()) errors.firstName = "Введите имя";
      if (!middleName.trim()) errors.middleName = "Введите отчество";
      if (teacher && !teacherSecretCode) errors.teacherSecretCode = "Введите секретный код";
      if (!teacher && !/^\p{L}{4}-\d{2}-\d{2}$/u.test(groupId)) errors.groupId = "Введите группу в формате АБВГ-01-26";
    }
    return Object.keys(errors).length === 0;
  }

  function showFailure(result: Failure) {
    for (const field of Object.keys(values) as Field[]) {
      const messages = result.fields?.[field];
      if (Array.isArray(messages) && messages.length) errors[field] = messages.join(" ");
    }
    if (result.errKey === "InvalidTeacherCode") errors.teacherSecretCode = "Неверный секретный код";
    if (step === "profile" && (errors.login || errors.password)) step = "credentials";
    if (!Object.keys(errors).length) error = failureText(result);
  }

  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (saving) return;
    error = "";
    if (!validate()) {
      await tick();
      focusFirst();
      return;
    }

    saving = true;
    try {
      const { login, password, firstName, lastName, middleName, groupId, teacherSecretCode } = values;
      if (step === "credentials") {
        const result = await ApiIdentityService.checkLogin(fetch, login);
        if (result.isOk) step = "profile";
        else showFailure(result);
      } else {
        const account = { login, password, firstName, lastName, middleName };
        const result =
          step === "login"
            ? await ApiIdentityService.authenticate(fetch, "login", { login, password })
            : teacher
              ? await ApiIdentityService.authenticate(fetch, "register-teacher", { ...account, teacherSecretCode })
              : await ApiIdentityService.authenticate(fetch, "register-student", { ...account, groupId });
        if (result.isOk) {
          await onidentity(result);
          return;
        }
        showFailure(result);
      }
    } finally {
      saving = false;
    }
    await tick();
    focusFirst();
  }
</script>

<svelte:head><title>{registering ? "Регистрация" : "Вход"} · tthack</title></svelte:head>

<section class="auth">
  <form bind:this={form} onsubmit={submit} oninput={edit} novalidate aria-busy={saving}>
    <fieldset disabled={saving}>
      <header>
        {#if step === "profile"}
          <button type="button" class="back" aria-label="Назад" onclick={() => changeStep("credentials")}>
            <Icon data={ArrowLeft02Icon} size={28} strokeWidth={1.7} />
          </button>
        {/if}
        <h1>{registering ? "Регистрация" : "Вход"}</h1>
      </header>
      <div class="progress-slot">
        {#if registering}
          <div
            class="steps"
            role="progressbar"
            aria-label="Этап регистрации"
            aria-valuemin="1"
            aria-valuemax="2"
            aria-valuenow={step === "profile" ? 2 : 1}
          >
            <span class="active"></span><span class:active={step === "profile"}></span>
          </div>
        {/if}
      </div>
      {#if joining}<p class="quiet">Для подключения по приглашению войдите как студент.</p>{/if}
      {#key step}
        <div class="stage">
          {#if step === "profile"}
            <AuthField
              name="lastName"
              label="Фамилия"
              autocomplete="family-name"
              bind:value={values.lastName}
              error={errors.lastName}
            />
            <AuthField
              name="firstName"
              label="Имя"
              autocomplete="given-name"
              bind:value={values.firstName}
              error={errors.firstName}
            />
            <AuthField
              name="middleName"
              label="Отчество"
              autocomplete="additional-name"
              bind:value={values.middleName}
              error={errors.middleName}
            />

            <div class="roles" class:teacher role="radiogroup" aria-label="Роль">
              <label><input type="radio" name="role" value={false} bind:group={teacher} />Я студент</label>
              <label><input type="radio" name="role" value={true} bind:group={teacher} />Я преподаватель</label>
            </div>
            {#key teacher}
              <div class="role-field">
                {#if teacher}
                  <AuthField
                    name="teacherSecretCode"
                    label="Секретный код"
                    icon={TeacherCodeIcon}
                    secret
                    bind:value={values.teacherSecretCode}
                    error={errors.teacherSecretCode}
                  />
                {:else}
                  <AuthField
                    name="groupId"
                    label="Группа"
                    icon={GroupIcon}
                    placeholder="АБВГ-01-26"
                    format={formatGroup}
                    bind:value={values.groupId}
                    error={errors.groupId}
                  />
                {/if}
              </div>
            {/key}
          {:else}
            <AuthField
              name="login"
              label="Логин"
              icon={UserIcon}
              autocomplete="username"
              bind:value={values.login}
              error={errors.login}
            />
            <AuthField
              name="password"
              label="Пароль"
              icon={LockIcon}
              secret
              autocomplete={registering ? "new-password" : "current-password"}
              bind:value={values.password}
              error={errors.password}
            />
          {/if}
        </div>
      {/key}
      {#if error}<p class="field-error" role="alert">{error}</p>{/if}
      <footer>
        <p>
          {registering ? "Уже есть аккаунт?" : "Нет аккаунта?"}
          <button type="button" class="link" onclick={() => changeStep(registering ? "login" : "credentials")}>
            {registering ? "Войти" : "Зарегистрироваться"}
          </button>
        </p>
        <button type="submit" class="primary" aria-label={submitLabel}>
          {#if saving}<span class="spinner" aria-hidden="true"></span>{:else}{submitLabel}{/if}
        </button>
      </footer>
    </fieldset>
  </form>
</section>

<style>
  .auth {
    --danger: #b74050;
    height: 100dvh;
    overflow-y: auto;
    scrollbar-gutter: stable both-edges;
    display: grid;
    grid-template-columns: 1fr 1fr;
    background: linear-gradient(to right, var(--editor-surface) 50%, var(--surface) 50%);
  }
  form {
    grid-column: 2;
    place-self: start center;
    width: min(27.5rem, 100% - 6rem);
    /* Anchor every state to the height of the full profile step. */
    padding-block: clamp(2rem, 50dvh - 19rem, 25dvh) 2rem;
  }
  fieldset {
    opacity: 1;
  }
  .stage {
    display: grid;
    gap: 0.625rem;
  }
  header {
    position: relative;
  }
  h1 {
    font-size: 2.625rem;
    letter-spacing: -0.04em;
  }
  .back {
    position: absolute;
    right: calc(100% + 0.625rem);
    inset-block: 0;
    margin-block: auto;
    padding: 0;
    width: 2.375rem;
    height: 2.375rem;
    border: 0;
    border-radius: 50%;
  }
  .progress-slot {
    display: grid;
    align-items: center;
    height: 3rem;
  }
  .quiet {
    margin-bottom: 1.5rem;
  }
  .steps {
    display: flex;
    gap: 0.5rem;
  }
  .steps span {
    flex: 1;
    height: 0.25rem;
    border-radius: 0.25rem;
    background: var(--border);
  }
  .steps .active {
    background: var(--primary);
  }
  .roles {
    display: flex;
    position: relative;
    border-bottom: 1px solid var(--border);
    margin-block: -0.875rem 0.875rem;
  }
  .roles label {
    position: relative;
    flex: 1;
    text-align: center;
    cursor: pointer;
    padding: 0.75rem 0;
    font-size: 0.9375rem;
    color: var(--muted);
  }
  .roles input {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    opacity: 0;
    cursor: inherit;
  }
  .roles label:has(:focus-visible) {
    outline: 2px solid var(--primary);
  }
  .roles label:has(:checked),
  .roles label:hover {
    color: var(--primary);
  }
  .roles::after {
    content: "";
    position: absolute;
    left: 0;
    bottom: -1px;
    height: 2px;
    width: 50%;
    background: var(--primary);
  }
  .roles.teacher::after {
    transform: translateX(100%);
  }
  .field-error {
    margin-top: -1.375rem;
    padding: 0.25rem 0.5rem 0;
    font-size: 0.8125rem;
    line-height: 1.125rem;
  }
  footer {
    display: grid;
    margin-top: 0.25rem;
    gap: 1rem;
    color: var(--muted);
    font-size: 0.875rem;
  }
  .link,
  .link:not(:disabled):hover {
    display: inline;
    padding: 0;
    min-height: 0;
    background: transparent;
    border: 0;
  }
  .link:hover {
    text-decoration: underline;
    text-underline-offset: 0.2em;
  }
  .primary {
    min-height: 3.25rem;
    font-size: 1rem;
    border-radius: 0.75rem;
  }
  .spinner {
    width: 1.25rem;
    height: 1.25rem;
    border: 2px solid #ffffff66;
    border-top-color: white;
    border-radius: 50%;
    animation: spin 0.75s linear infinite;
  }
  @keyframes spin {
    to {
      transform: rotate(360deg);
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .stage,
    .role-field {
      animation: enter var(--motion-move);
    }
    .roles::after {
      transition: transform var(--motion-move);
    }
    .roles label {
      transition: color var(--motion-color);
    }
  }
  @keyframes enter {
    from {
      opacity: 0;
    }
  }
</style>
