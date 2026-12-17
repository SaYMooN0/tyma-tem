export type TestMetric = {
  testVersionId: string;
  testName: string;
  publishedAt: string;
  draftCreatedAt: string | null;
  assignedAt: string | null;
  questionCount: number;
  bankCount: number;
  pilot: boolean;
  baselineMinutes: number | null;
};

export type SubmissionMetric = {
  sessionId: string;
  sessionName: string;
  closedAt: string;
  started: number;
  accepted: number;
  pilot: boolean;
};

function median(minutes: number[]) {
  if (!minutes.length) return null;
  minutes.sort((a, b) => a - b);
  const mid = Math.floor(minutes.length / 2);
  return minutes.length % 2 ? minutes[mid] : (minutes[mid - 1] + minutes[mid]) / 2;
}

export function elapsed(test: TestMetric) {
  if (!test.draftCreatedAt || !test.assignedAt) return null;
  const ms = Date.parse(test.assignedAt) - Date.parse(test.draftCreatedAt);
  return ms >= 0 ? ms / 60000 : null;
}

function fraction(numerator: number, denominator: number) {
  return { numerator, denominator, percent: denominator ? (100 * numerator) / denominator : null };
}

export function summarize(
  tests: TestMetric[],
  sessions: SubmissionMetric[],
  pilot: boolean,
  since: number,
  until: number
) {
  const within = (value: string) => {
    const date = Date.parse(value);
    return date >= since && date <= until;
  };
  const minutes: number[] = [];
  const previous: number[] = [];
  const matched: number[] = [];
  let published = 0,
    questions = 0,
    bank = 0;
  let closed = 0,
    started = 0,
    accepted = 0;
  for (const test of tests) {
    if (test.pilot !== pilot) continue;
    if (within(test.publishedAt)) {
      published++;
      questions += test.questionCount;
      bank += test.bankCount;
    }
    const duration = elapsed(test);
    if (duration === null || !test.assignedAt || !within(test.assignedAt)) continue;
    minutes.push(duration);
    // Compare the same set of matched tests in both tools, even when some baselines are missing.
    if (test.baselineMinutes && test.baselineMinutes > 0) {
      previous.push(test.baselineMinutes);
      matched.push(duration);
    }
  }
  for (const session of sessions) {
    if (session.pilot !== pilot || !within(session.closedAt)) continue;
    closed++;
    started += session.started;
    accepted += session.accepted;
  }
  const baseline = median(previous);
  const comparison = median(matched);
  return {
    median: median(minutes),
    assigned: minutes.length,
    baseline,
    comparison,
    pairs: matched.length,
    change: baseline && comparison !== null ? ((comparison - baseline) / baseline) * 100 : null,
    published,
    reuse: fraction(bank, questions),
    closed,
    submissions: fraction(accepted, started)
  };
}

const decimal = new Intl.NumberFormat("ru", { maximumFractionDigits: 2 });
const shortMinutes = new Intl.NumberFormat("ru", { maximumFractionDigits: 4 });
export const duration = (value: number | null) =>
  value === null
    ? "Нет данных"
    : value > 0 && value < 0.0001
      ? "< 0,0001 мин"
      : (value < 1 ? shortMinutes : decimal).format(value) + " мин";
export const percentage = (value: number | null) => (value === null ? "Нет данных" : decimal.format(value) + " %");
