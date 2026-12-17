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
  let teacher = $state(untrack(() => !joining && role === "teacher"));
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
  <div class="art">
    <div class="brand"><img src="/tthack.png" alt="" width="42" height="38" />tthack</div>
  </div>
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
      {#if joining}
        <p class="invitation">
          <strong>Приглашение на тест</strong>
          {registering
            ? "Зарегистрируйтесь как студент, чтобы подключиться."
            : "Войдите как студент, чтобы подключиться."}
        </p>
      {/if}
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

            {#if !joining}
              <div class="roles" class:teacher role="radiogroup" aria-label="Роль">
                <label><input type="radio" name="role" value={false} bind:group={teacher} />Я студент</label>
                <label><input type="radio" name="role" value={true} bind:group={teacher} />Я преподаватель</label>
              </div>
            {/if}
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
    scrollbar-gutter: stable;
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
  .art {
    position: sticky;
    top: 0;
    height: 100dvh;
    background: var(--editor-surface);
  }
  .art::before,
  .art::after {
    content: "";
    position: absolute;
    inset: 0;
    pointer-events: none;
  }
  .art::before {
    background: radial-gradient(circle, var(--primary-border) 1px, transparent 1.3px) center / 24px 24px;
    mask-image: radial-gradient(ellipse, black 18%, transparent 72%);
  }
  .art::after {
    background: url("/login-cards.svg") center / min(87%, 78dvh, 45rem) auto no-repeat;
  }
  .brand {
    position: absolute;
    top: clamp(1.5rem, 5vh, 3.5rem);
    left: clamp(1.5rem, 3.5vw, 4rem);
    display: flex;
    align-items: center;
    gap: 0.625rem;
    color: var(--text);
    font-size: 1.5rem;
    letter-spacing: -0.045em;
    font-weight: 800;
  }
  .brand img {
    border-radius: 20%;
  }
  form {
    place-self: center;
    width: min(27.5rem, 100% - 6rem);
    padding-block: 2rem 3rem;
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
  .invitation {
    margin-bottom: 1.5rem;
    padding-left: 0.875rem;
    border-left: 3px solid var(--accent);
    color: var(--muted);
    font-size: 0.9375rem;
    line-height: 1.45;
  }
  .invitation strong {
    display: block;
    color: var(--text);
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
  @media (width < 54rem) {
    .auth {
      grid-template-columns: minmax(0, 1fr);
      grid-template-rows: auto 1fr;
      padding-inline: clamp(1rem, 5vw, 2rem);
    }
    .art {
      position: static;
      height: auto;
      width: min(27.5rem, 100%);
      justify-self: center;
      padding-block: clamp(1rem, 4dvh, 2rem);
      background: none;
    }
    .art::before,
    .art::after {
      content: none;
    }
    .brand {
      position: static;
      gap: 0.5rem;
      font-size: 1.25rem;
    }
    .brand img {
      width: 2.25rem;
      height: auto;
    }
    form {
      align-self: start;
      width: min(27.5rem, 100%);
      padding-top: clamp(0.75rem, 38dvh - 15rem, 6rem);
    }
    header {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    .back {
      position: static;
      flex: none;
    }
  }
  @media (width < 54rem), (height < 42rem) {
    h1 {
      font-size: clamp(1.75rem, 8vw, 2rem);
    }
    .progress-slot {
      height: 2rem;
    }
  }
  @media (height < 42rem) {
    form {
      padding-block: 0.875rem;
    }
    .stage {
      gap: 0.375rem;
    }
    footer {
      gap: 0.625rem;
    }
  }
  @media (width < 54rem) and (height < 30rem) {
    .art {
      display: none;
    }
    form {
      padding-block: 0.75rem;
    }
    .progress-slot:empty {
      height: 1rem;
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
