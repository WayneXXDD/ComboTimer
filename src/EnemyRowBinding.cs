namespace WayneComboTimer;

// Enemy-list number arrays are in logical row order; ULD render nodes need not be.
internal static class EnemyRowBinding
{
    internal static uint EntityForComponent(ReadOnlySpan<nint> components, ReadOnlySpan<uint> entities, nint component)
    {
        if (component == 0) return 0;
        uint result = 0;
        for (int i = 0; i < Math.Min(components.Length, entities.Length); i++)
        {
            if (components[i] != component || entities[i] == 0) continue;
            if (result != 0 && result != entities[i]) return 0;
            result = entities[i];
        }
        return result;
    }
}
