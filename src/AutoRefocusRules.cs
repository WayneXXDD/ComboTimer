namespace WayneComboTimer;

public sealed class AutoRefocusSettings
{
    public bool Enabled { get; set; }
}

internal readonly record struct RefocusObject(ulong Id, uint DataId, byte Kind);
internal enum AutoRefocusState { Disabled, WaitingForDuty, Conflict, Active, Faulted, Disposed }

internal sealed class AutoRefocusMemory
{
    internal const ulong InvalidId = 0xE0000000;
    private RefocusObject? remembered;
    private ulong blockedCurrent;
    internal ulong DesiredId { get; private set; }
    internal static bool Valid(ulong id) => id != 0 && id != InvalidId && id != ulong.MaxValue;

    internal void Intent(ulong id)
    {
        if (!Valid(id))
        {
            blockedCurrent = DesiredId;
            DesiredId = 0;
            remembered = null;
            return;
        }
        if (DesiredId != id) remembered = null;
        DesiredId = id;
        blockedCurrent = 0;
    }

    internal void Observe(RefocusObject? current)
    {
        if (current is not { } value || !Valid(value.Id) || value.Id == blockedCurrent) return;
        DesiredId = value.Id;
        remembered = value;
    }

    internal bool Matches(RefocusObject candidate)
        => Valid(DesiredId) && candidate.Id == DesiredId &&
            (remembered is not { } old || (candidate.DataId == old.DataId && candidate.Kind == old.Kind));

    internal void Clear() { DesiredId = blockedCurrent = 0; remembered = null; }
}

internal enum DrModuleState { Clear, Active, Unknown, Ambiguous }

internal static class DrModuleRules
{
    internal static bool IsSource(string name) => name is "DailyRoutines" or "FuckDailyRoutines";
    internal static DrModuleState Resolve(int loaded, bool? active, bool success)
        => loaded == 0 ? DrModuleState.Clear : loaded > 1 ? DrModuleState.Ambiguous
            : !success || active is null ? DrModuleState.Unknown
            : active.Value ? DrModuleState.Active : DrModuleState.Clear;
}
