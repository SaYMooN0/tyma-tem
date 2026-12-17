import { ApiBackendService } from "../backend-service";
import type { Failure } from "../backend-result";
import type { TestMetric, SubmissionMetric } from "../metrics";

class MetricsService<T extends { pilot: boolean }> extends ApiBackendService {
  constructor(service: string) {
    super(service);
  }
  list(f: typeof fetch, token: string) {
    return this.GET<Failure, { items: T[] }>(f, "/metrics", { token, signal: AbortSignal.timeout(15000) });
  }
  update(f: typeof fetch, token: string, id: string, input: { pilot: boolean; baselineMinutes?: number | null }) {
    return this.PUT<Failure, typeof input>(f, "/metrics/" + id, input, { token, signal: AbortSignal.timeout(15000) });
  }
}

export const publicationMetrics = new MetricsService<TestMetric>("sessions");
export const submissionMetrics = new MetricsService<SubmissionMetric>("test-taking");
