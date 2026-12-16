export type EmptySuccess = Record<never, never>;

export type Ok<T extends object> = { isOk: true } & T;
export type Err<E extends Failure> = { isOk: false } & E;
export type Result<T extends object, E extends Failure> = Ok<T> | Err<E>;

export type FetchErr = {
  errKey: "FetchErr";
  fetchErrCase: "Unavailable" | "CannotConnect" | "Aborted" | "Timeout" | "InvalidResponse";
};

export type BackendResult<E extends Failure, A extends object> = Result<
  A,
  E | FetchErr | { errKey: "InternalError" } | { errKey: "MalformedJson" }
>;

export type Failure = { errKey: string; message?: string; fields?: Record<string, string[]> };
export function failureText(result: Failure | FetchErr) {
  if ("fetchErrCase" in result) {
    switch (result.fetchErrCase) {
      case "Aborted":
        return "";
      case "Timeout":
        return "Время ожидания истекло. Повторите запрос.";
      case "InvalidResponse":
        return "Сервис вернул неожиданный ответ.";
      default:
        return "Нет связи с сервисом. Повторите запрос.";
    }
  }
  return result.message ?? "Не удалось выполнить запрос. Попробуйте ещё раз.";
}

// A failed response does not establish whether the service committed a write.
export function writeUnconfirmed({ errKey }: Failure) {
  return errKey === "FetchErr" || errKey === "InternalError" || errKey === "Unavailable";
}
