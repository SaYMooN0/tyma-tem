import { goto } from "$app/navigation";
import { ApiTestsCreationService as drafts, type DraftCard } from "$lib/ts/backend/tests-creation";
import { failureText } from "$lib/ts/backend-result";

type ListState =
  | { stateName: "loading" }
  | { stateName: "error"; message: string }
  | { stateName: "empty" }
  | { stateName: "loaded"; items: DraftCard[] };

export function requestDrafts(f: typeof fetch, token: string) {
  const controller = new AbortController();
  return { controller, result: drafts.list(f, token, controller.signal) };
}

export class DraftList {
  state = $state.raw<ListState>({ stateName: "loading" });
  items = $derived(this.state.stateName === "loaded" ? this.state.items : []);
  refreshing = $state(false);
  refreshError = $state("");
  deleting = $state(false);
  deleteError = $state("");
  #pending?: AbortController;
  #mutation?: AbortController;

  async receive(request: ReturnType<typeof requestDrafts>) {
    this.#pending?.abort();
    const { controller, result } = request;
    this.#pending = controller;
    this.refreshing = true;
    this.refreshError = "";
    try {
      const response = await result;
      if (controller.signal.aborted) return;
      if (response.isOk) {
        this.state = response.items.length ? { stateName: "loaded", items: response.items } : { stateName: "empty" };
      } else if (response.errKey === "Unauthenticated") {
        sessionStorage.removeItem("tthack.identity");
        await goto("/login", { replace: true });
      } else this.#failed(failureText(response));
    } catch {
      if (!controller.signal.aborted) this.#failed("Не удалось получить список черновиков.");
    } finally {
      if (this.#pending === controller) {
        this.#pending = undefined;
        this.refreshing = false;
      }
    }
  }

  #failed(message: string) {
    if (this.state.stateName === "loaded" || this.state.stateName === "empty") this.refreshError = message;
    else this.state = { stateName: "error", message };
  }

  async remove(token: string, id: string) {
    if (this.deleting) return false;
    const controller = new AbortController();
    this.#mutation = controller;
    this.deleting = true;
    this.deleteError = "";
    try {
      const response = await drafts.delete(fetch, token, id, controller.signal);
      if (controller.signal.aborted) return false;
      if (!response.isOk) {
        this.deleteError = failureText(response);
        return false;
      }
      // An earlier refresh must not put a deleted draft back into the list.
      this.#pending?.abort();
      this.refreshing = false;
      const items = this.items.filter((item) => item.draftTestId !== id);
      this.state = items.length ? { stateName: "loaded", items } : { stateName: "empty" };
      return true;
    } catch {
      if (!controller.signal.aborted) this.deleteError = "Не удалось удалить черновик. Повторите попытку.";
      return false;
    } finally {
      this.deleting = false;
    }
  }

  dispose() {
    this.#pending?.abort();
    this.#mutation?.abort();
  }
}
