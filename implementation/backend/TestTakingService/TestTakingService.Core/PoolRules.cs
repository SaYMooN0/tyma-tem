namespace TestTakingService.Core;

public static class PoolRules
{
    public static int[] Plan(int deficit) {
        if (deficit <= 0) return [];
        var count = deficit + 1 + (deficit + 19) / 20;
        return Enumerable.Range(0, (count + 99) / 100).Select(batch => Math.Min(100, count - 100 * batch)).ToArray();
    }
}