namespace WayneComboTimer;

internal enum DrModuleState { Clear, Active, Unknown, Ambiguous }

internal static class DrModuleRules
{
    internal static bool IsSource(string name) => name is "DailyRoutines" or "FuckDailyRoutines";
    internal static DrModuleState Resolve(int loaded, bool? active, bool success)
        => loaded == 0 ? DrModuleState.Clear : loaded > 1 ? DrModuleState.Ambiguous
            : !success || active is null ? DrModuleState.Unknown
            : active.Value ? DrModuleState.Active : DrModuleState.Clear;
}
