namespace Shared.Domain.Tests.Rules;

internal static class SlotAssignment
{
    // An augmenting path can move a previously assigned question to another allowed slot.
    // The full matching detects overlapping random pools where a greedy selection can get stuck.
    public static bool TryAssign(Guid[][] candidates, out Guid[] result) {
        var assignedSlot = new Dictionary<Guid, int>();
        var assignments = new Guid[candidates.Length];
        foreach (var slot in Enumerable.Range(0, candidates.Length).OrderBy(index => candidates[index].Length)) {
            if (Assign(slot, [])) continue;
            result = [];
            return false;
        }
        result = assignments;
        return true;

        bool Assign(int slot, HashSet<Guid> visited) {
            foreach (var question in candidates[slot]) {
                if (!visited.Add(question)) continue;
                if (assignedSlot.TryGetValue(question, out var previous) && !Assign(previous, visited)) continue;
                assignedSlot[question] = slot;
                assignments[slot] = question;
                return true;
            }
            return false;
        }
    }
}