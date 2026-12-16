namespace MonitoringService.Core;

public sealed record PresencePoint(Guid PageInstanceId, long Sequence, bool Visible, bool Focused, DateTime At);

public sealed record PresenceInterval(long From, long To, string Kind, bool Open);

public sealed record Presence(
    PresenceInterval[] Intervals,
    DateTimeOffset? LastPresenceAt,
    DateTimeOffset ObservedAt,
    long DurationMs,
    long AwayMs,
    long UnknownMs
)
{
    private const int LeaseMs = 16_000;
    private const int HandoffMs = 450;
    private sealed record Change(Guid Page, bool Active, bool Add);
    private sealed record Slice(long From, long To, string Kind, Guid[] Active);

    public static Presence Calculate(IEnumerable<PresencePoint> points, DateTimeOffset start, DateTimeOffset? finishedAt,
        DateTimeOffset now) {
        var from = start.ToUnixTimeMilliseconds();
        var end = (finishedAt ?? now).ToUnixTimeMilliseconds();
        SortedDictionary<long, List<Change>> edges = new() { [from] = [], [end] = [] };
        DateTimeOffset? last = null;
        foreach (var page in points.Where(p => p.At <= (finishedAt ?? now)).GroupBy(p => p.PageInstanceId)) {
            var samples = page.OrderBy(p => p.At).ThenBy(p => p.Sequence).ToArray();
            for (var index = 0; index < samples.Length; index++) {
                var point = samples[index];
                if (last is null || last < point.At) last = point.At;
                var at = new DateTimeOffset(point.At).ToUnixTimeMilliseconds();
                var next = index + 1 == samples.Length ? end : new DateTimeOffset(samples[index + 1].At).ToUnixTimeMilliseconds();
                var left = Math.Max(from, at);
                var right = Math.Min(at + LeaseMs, next);
                if (right <= left) continue;
                Add(left, new(page.Key, point.Visible && point.Focused, true));
                Add(right, new(page.Key, point.Visible && point.Focused, false));
            }
        }

        HashSet<Guid> known = [], active = [];
        List<Slice> slices = [];
        var previous = from;
        foreach (var (time, changes) in edges) {
            if (previous < time) {
                var kind = active.Count > 0 ? "active" : known.Count > 0 ? "away" : "unknown";
                if (kind != "active" && slices.LastOrDefault()?.Kind == kind)
                    slices[^1] = slices[^1] with { To = time };
                else slices.Add(new(previous, time, kind, [.. active]));
            }
            foreach (var change in changes) {
                if (change.Add) {
                    known.Add(change.Page);
                    if (change.Active) active.Add(change.Page);
                }
                else {
                    known.Remove(change.Page);
                    active.Remove(change.Page);
                }
            }
            previous = time;
        }

        List<PresenceInterval> intervals = [];
        for (var index = 0; index < slices.Count; index++) {
            var slice = slices[index];
            if (slice.Kind == "active") continue;
            if (slice.Kind == "away" && slice.To - slice.From <= HandoffMs && index > 0 && index + 1 < slices.Count &&
                slices[index - 1].Active.Any(page => slices[index + 1].Active.Any(next => page != next))) continue;
            intervals.Add(new(slice.From, slice.To, slice.Kind, finishedAt is null && slice.To == end));
        }
        return new([.. intervals], last, now, Math.Max(0, end - from), Total("away"), Total("unknown"));

        void Add(long time, Change change) {
            if (!edges.TryGetValue(time, out var changes)) edges[time] = changes = [];
            changes.Add(change);
        }

        long Total(string kind) => intervals.Where(i => i.Kind == kind).Sum(i => i.To - i.From);
    }
}