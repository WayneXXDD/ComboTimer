namespace WayneComboTimer;

internal sealed class PingWorldCache
{
    private uint world;
    private uint dataCenter;

    internal bool TryGet(uint id, out uint result)
    {
        if (id == 0) Store(0, 0);
        result = dataCenter;
        return id == 0 || (id == world && result != 0);
    }

    internal void Store(uint id, uint value)
    {
        world = id;
        dataCenter = value;
    }
}

internal static class FpsSummary
{
    internal static (float Average, float Minimum) Calculate(Queue<float> samples, bool average, bool minimum)
    {
        if (samples.Count == 0 || (!average && !minimum)) return default;
        double total = 0;
        float lowest = float.PositiveInfinity;
        foreach (float fps in samples)
        {
            if (average) total += fps;
            if (minimum && fps < lowest) lowest = fps;
        }
        // Match Enumerable.Average(IEnumerable<float>) including its final float conversion.
        return (average ? (float)(total / samples.Count) : 0, minimum ? lowest : 0);
    }
}
