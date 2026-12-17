import { failureText, writeUnconfirmed, type Failure } from "$lib/ts/backend-result";
import { ApiTestsCreationService as drafts, type Draft } from "$lib/ts/backend/tests-creation";
import type { TestContent } from "$lib/ts/backend/questions";
import { confirmation, issuesFor, type Confirmation, type Issue } from "./publication";

type PublicationState =
  | { stateName: "checking" }
  | { stateName: "failed"; error: string }
  | { stateName: "blocked"; issues: Issue[] }
  | { stateName: "publishing" }
  | Confirmation;

export class PublicationFlow {
  state = $state.raw<PublicationState>({ stateName: "checking" });
  readonly publishing = $derived(this.state.stateName === "publishing");
  readonly previewLink: string;
  private readonly id: string;
  private revision: number;
  private request?: AbortController;

  constructor(draft: Draft) {
    this.id = draft.draftTestId;
    this.previewLink = "/drafts/" + this.id + "/preview";
    this.revision = draft.revision;
    this.restore(draft);
  }

  restore({ revision, publication }: Draft) {
    this.cancel();
    this.revision = revision;
    if (publication?.draftRevision !== revision) this.state = { stateName: "checking" };
    else if (publication.publishedVersion)
      this.state = { stateName: "published", version: publication.publishedVersion };
    else this.state = { stateName: "waiting", publicationId: publication.publicationId };
  }

  cancel() {
    this.request?.abort();
    this.request = undefined;
  }

  private failed(error: string, issues: Issue[]) {
    this.state = issues.length ? { stateName: "blocked", issues } : { stateName: "failed", error };
  }

  private reject(result: Failure) {
    this.failed(failureText(result), issuesFor(result.fields));
  }

  async check(token: string, content: TestContent) {
    const { stateName } = this.state;
    if (this.request || stateName === "published" || stateName === "stale") return;
    if (this.state.stateName === "waiting") return this.confirmPublication(token, this.state.publicationId);
    this.state = { stateName: "checking" };
    const request = this.begin();
    try {
      const result = await drafts.preview(fetch, token, content, crypto.randomUUID(), this.signal(request));
      if (request.signal.aborted) return;
      if (result.isOk) this.state = { stateName: "ready" };
      else this.reject(result);
    } finally {
      if (this.request === request) this.request = undefined;
    }
  }

  async publish(token: string) {
    if (this.request || this.state.stateName !== "ready") return;
    this.state = { stateName: "publishing" };
    const request = this.begin();
    try {
      const result = await drafts.publish(fetch, token, this.id, this.revision, this.signal(request));
      if (request.signal.aborted) return;
      if (!result.isOk) {
        if (result.errKey === "DraftRevisionChanged") this.state = { stateName: "stale" };
        else if (writeUnconfirmed(result)) this.state = { stateName: "waiting", error: failureText(result) };
        else this.reject(result);
        return;
      }
      await this.confirmPublication(token, result.publicationId);
    } finally {
      if (this.request === request) this.request = undefined;
    }
  }

  private signal(request: AbortController) {
    return AbortSignal.any([request.signal, AbortSignal.timeout(30000)]);
  }

  private begin() {
    const controller = new AbortController();
    this.request = controller;
    return controller;
  }

  // A lost POST response is ambiguous. Read the revision before offering another publication.
  private async confirmPublication(token: string, publicationId?: string) {
    this.state = { stateName: "publishing" };
    const request = this.begin();
    try {
      for (let count = 0; count < 20 && !request.signal.aborted; count++) {
        const updated = await drafts.read(fetch, token, this.id, this.signal(request));
        if (request.signal.aborted) return;
        if (!updated.isOk) {
          this.state = { stateName: "waiting", publicationId, error: failureText(updated) };
          return;
        }
        const status = confirmation(this.revision, publicationId, updated);
        if (status.stateName !== "waiting") {
          this.state = status;
          return;
        }
        publicationId = status.publicationId;
        await new Promise((resolve) => setTimeout(resolve, 750));
      }
      if (!request.signal.aborted) this.state = { stateName: "waiting", publicationId };
    } finally {
      if (this.request === request) this.request = undefined;
    }
  }
}
