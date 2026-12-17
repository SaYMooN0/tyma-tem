const round = value => Math.round(value * 100) / 100;
export const now = () => performance.now();
export const log = record => console.log(JSON.stringify({ at: new Date().toISOString(), ...record }));

export function stats(values) {
  const sorted = [...values].sort((a, b) => a - b);
  const at = p => round(sorted[Math.ceil(sorted.length * p) - 1]);
  return { count: values.length, p50Ms: at(.5), p95Ms: at(.95), p99Ms: at(.99), maxMs: at(1),
    over1s: sorted.filter(ms => ms > 1000).length };
}

// Only complete seconds enter the peak and sustained rates. Keep the final partial
// second in the raw series and include all requests in the average.
export function rates(bins, seconds) {
  const full = bins.slice(0, Math.floor(seconds));
  const windows = [];
  for (let i = 10; i <= full.length; i++) {
    windows.push(full.slice(i - 10, i).reduce((a, b) => a + b, 0) / 10);
  }
  return {
    avgRps: round(bins.reduce((a, b) => a + b, 0) / seconds),
    maxRps: full.length ? Math.max(...full) : null,
    min10sRps: windows.length ? Math.min(...windows) : null,
    max10sRps: windows.length ? Math.max(...windows) : null
  };
}

export class Metrics {
  started = now();
  startedAt = Date.now();
  cpu = process.cpuUsage();
  bins = [];
  requests = 0;
  savedInWindow = 0;
  responses = {};
  errors = 0;
  samples = {};
  failures = {};
  examples = [];
  expected = 0;
  switches = [];
  pending = new Set();
  windows = new Set();
  verification = { acknowledged: 0, verified: 0, lost: 0, wrongPoints: 0 };

  request() {
    this.requests++;
    const second = Math.floor((now() - this.started) / 1000);
    this.bins[second] = (this.bins[second] ?? 0) + 1;
  }
  response(code) {
    this.responses[code] = (this.responses[code] ?? 0) + 1;
  }
  sample(name, value) {
    (this.samples[name] ??= []).push(value);
  }
  fail(name, error, id) {
    this.errors++;
    const key = [name, error.status, error.body?.errKey, error.cause?.code].filter(Boolean).join(' ');
    this.failures[key] = (this.failures[key] ?? 0) + 1;
    if (this.examples.length < 12) this.examples.push({ key, id, message: error.message.slice(0, 180) });
  }
  async measure(name, action) {
    const before = now();
    try {
      const result = await action();
      this.sample(name, now() - before);
      return result;
    } catch (error) {
      this.sample(name + 'Failed', now() - before);
      throw error;
    }
  }
  background(name, id, action) {
    const task = action().catch(error => this.fail(name, error, id)).finally(() => this.pending.delete(task));
    this.pending.add(task);
  }
  stop() {
    this.elapsed = now() - this.started;
    const { user, system } = process.cpuUsage(this.cpu);
    this.generator = { cpuCores: round((user + system) / 1000 / this.elapsed), rssMiB: round(process.memoryUsage.rss() / 1048576) };
  }
  async drain() {
    // Teacher clocks remain independent. Wait only when reporting, including
    // pending answers that started in this phase and returned in the next.
    await Promise.allSettled(this.windows);
    while (this.pending.size) await Promise.all(this.pending);
  }
  report() {
    const seconds = this.elapsed / 1000;
    const bins = Array.from({ length: Math.ceil(seconds) }, (_, i) => this.bins[i] ?? 0);
    const saves = this.samples.save?.length ?? 0;
    const missingSse = this.expected - (this.samples.sse?.length ?? 0);
    const errorRate = (this.errors + missingSse) / Math.max(1, this.requests + this.expected);
    return {
      startedAt: this.startedAt, elapsedMs: round(this.elapsed), requests: this.requests, responses: this.responses,
      ...rates(bins, seconds), requestsPerSecond: bins, generator: this.generator,
      ...Object.fromEntries(Object.entries(this.samples).map(([name, values]) => [name, stats(values)])),
      switches: this.switches, expected: this.expected, missingSse,
      missingQuestions: this.expected - (this.samples.question?.length ?? 0),
      missingSaves: this.expected - saves, savedInWindow: this.savedInWindow, savesPerSecond: round(this.savedInWindow / seconds),
      errors: this.errors, technicalErrorPct: Math.round(errorRate * 1e6) / 1e4,
      failures: this.failures, examples: this.examples
    };
  }
}

export function passed(report) {
  return report.streams === report.students && report.save?.p95Ms <= 300 && report.save?.p99Ms <= 750
    && report.question?.p95Ms <= 500 && report.question?.p99Ms <= 1000 && report.technicalErrorPct < .1
    && report.missingSaves === 0 && report.missingQuestions === 0;
}
