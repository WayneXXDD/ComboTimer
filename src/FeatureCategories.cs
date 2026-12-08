namespace WayneComboTimer;

internal sealed record FeatureCategory(string Name, IReadOnlyList<int> Features);

internal static class FeatureCategories
{
    // IDs 0..6 retain the original Modules array. ID 9 is retired; do not reuse it.
    internal static IReadOnlyList<FeatureCategory> All { get; } =
    [
        new("Combat", [0, 7, 8]),
        new("UI", [1, 2, 4, 3, 10, 11, 15, 16, 23]),
        new("System", [5, 6]),
        new("Automation", [12, 13, 14]),
        new("Secret", [17, 18, 19, 20, 22, 21]),
    ];
}
