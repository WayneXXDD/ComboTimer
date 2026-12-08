using WayneComboTimer;

int checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new InvalidOperationException(message);
}

Check(DrModuleRules.IsSource("DailyRoutines") && DrModuleRules.IsSource("FuckDailyRoutines") &&
    !DrModuleRules.IsSource("Other"), "Only the supplied DR/FDR source identities should participate in conflict checks.");
Check(DrModuleRules.Resolve(0, null, false) == DrModuleState.Clear, "No source must not block the module.");
Check(DrModuleRules.Resolve(1, false, true) == DrModuleState.Clear, "A disabled source module must not block Nexus.");
Check(DrModuleRules.Resolve(1, true, true) == DrModuleState.Active, "An enabled source module must block Nexus.");
Check(DrModuleRules.Resolve(1, null, true) == DrModuleState.Unknown, "Unknown provider results must not mean disabled.");
Check(DrModuleRules.Resolve(1, false, false) == DrModuleState.Unknown, "Failed IPC must fail closed.");
Check(DrModuleRules.Resolve(2, false, true) == DrModuleState.Ambiguous, "Two shared IPC providers must not be trusted.");

Console.WriteLine($"PASS: {checks} DR / FDR conflict resolution checks.");
