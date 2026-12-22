namespace WayneComboTimer;

internal sealed record FeatureCategory(string Name, IReadOnlyList<int> Features);

internal static class FeatureCategories
{
    internal const int Last = 41;
    internal const int AutoFate = 24;
    internal const int FateDependencies = 25;
    internal const int FateGreens = 26;
    internal const int FateRefuseTrade = 27;
    internal const int FateDutyRecovery = 28;
    internal const int FateInstanceSwitch = 29;
    internal const int FateChocobo = 30;
    internal const int FateItemSubmit = 31;
    internal static bool IsFateSupport(int id) => id is >= FateGreens and <= FateItemSubmit;
    // IDs 0..6 retain the original Modules array. ID 9 is retired; do not reuse it.
    internal static IReadOnlyList<FeatureCategory> All { get; } =
    [
        new("Combat", [0, 7, 8]),
        new("UI", [1, 2, 4, 3, 10, 11, 15, 16, 23]),
        new("System", [5, 6]),
        new("Automation", [12, 13, 14, 32, FateItemSubmit]),
        new("Inventory", [33,34,35,36]),
        new("Duty", [37,38]),
        new("Occult Crescent", [39,40,41]),
        new("Fate", [AutoFate, FateDependencies, FateChocobo, FateGreens, FateRefuseTrade, FateDutyRecovery, FateInstanceSwitch]),
        new("Secret", [17, 18, 19, 20, 22, 21]),
    ];
}
