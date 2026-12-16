export function formatGroup(value: string) {
  const letters = value
    .toUpperCase()
    .replace(/[^\p{L}]/gu, "")
    .slice(0, 4);
  const digits = value.replace(/\D/g, "").slice(0, 4);
  return [letters, digits.slice(0, 2), digits.slice(2)].filter(Boolean).join("-");
}

export function credentialErrors(login: string, password: string, registering: boolean) {
  const errors: { login?: string; password?: string } = {};
  if (!login.trim()) errors.login = "Введите логин";
  if (!password) errors.password = "Введите пароль";
  else if (registering && (!password.trim() || password.length < 8 || password.length > 256))
    errors.password = "Укажите пароль длиной от 8 до 256 символов.";
  return errors;
}
