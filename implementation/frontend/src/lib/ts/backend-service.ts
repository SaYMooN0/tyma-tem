import type { BackendResult, FetchErr } from "./backend-result";

type Failure = { errKey: string };
type Options = { token?: string; signal?: AbortSignal; idempotencyKey?: string };
type Method = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";

function fetchErr(fetchErrCase: FetchErr["fetchErrCase"]): FetchErr & { isOk: false } {
  return { isOk: false, errKey: "FetchErr", fetchErrCase };
}

export abstract class ApiBackendService {
  readonly #baseUrl: string;

  protected constructor(service: string) {
    this.#baseUrl = `/api/${service}`;
  }

  protected GET<E extends Failure, A extends object>(f: typeof fetch, url: string, options?: Options) {
    return this.#request<E, A>(f, "GET", url, undefined, options);
  }

  protected POST<E extends Failure, A extends object>(f: typeof fetch, url: string, body: unknown, options?: Options) {
    return this.#request<E, A>(f, "POST", url, body, options);
  }

  protected PUT<E extends Failure, A extends object>(f: typeof fetch, url: string, body: unknown, options?: Options) {
    return this.#request<E, A>(f, "PUT", url, body, options);
  }

  protected DELETE<E extends Failure, A extends object>(f: typeof fetch, url: string, options?: Options) {
    return this.#request<E, A>(f, "DELETE", url, undefined, options);
  }

  protected PATCH<E extends Failure, A extends object>(f: typeof fetch, url: string, body: unknown, options?: Options) {
    return this.#request<E, A>(f, "PATCH", url, body, options);
  }

  protected async file(f: typeof fetch, url: string, token: string, signal: AbortSignal) {
    const response = await f(this.#baseUrl + url, { signal, headers: { authorization: "Bearer " + token } });
    if (!response.ok) return undefined;
    return response.blob();
  }

  async #request<E extends Failure, A extends object>(
    f: typeof fetch,
    method: Method,
    url: string,
    data: unknown,
    { token, signal, idempotencyKey }: Options = {}
  ): Promise<BackendResult<E, A>> {
    const headers = new Headers({ Accept: "application/json" });
    if (token) headers.set("Authorization", `Bearer ${token}`);
    if (idempotencyKey) headers.set("Idempotency-Key", idempotencyKey);
    const body = data instanceof Blob ? data : JSON.stringify(data);
    if (method !== "GET")
      headers.set("Content-Type", data instanceof Blob ? data.type || "application/octet-stream" : "application/json");

    let response: Response;
    let text: string;
    try {
      response = await f(this.#baseUrl + url, { method, headers, body, signal, credentials: "include" });
      text = await response.text();
    } catch (reason) {
      if (signal?.reason?.name === "TimeoutError" || (reason instanceof Error && reason.name === "TimeoutError")) {
        return fetchErr("Timeout");
      }
      if (signal?.aborted || (reason instanceof Error && reason.name === "AbortError")) return fetchErr("Aborted");
      if (reason instanceof TypeError) return fetchErr("CannotConnect");
      throw reason;
    }

    if (response.status === 502 || response.status === 504) return fetchErr("Unavailable");
    try {
      const result = JSON.parse(text) as BackendResult<E, A>;
      if (result?.isOk !== response.ok) return fetchErr("InvalidResponse");
      return result;
    } catch (reason) {
      if (reason instanceof SyntaxError) return fetchErr("InvalidResponse");
      throw reason;
    }
  }
}
