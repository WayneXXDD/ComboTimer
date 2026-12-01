using System.Numerics;
using WayneComboTimer;

internal static class HpAndWindowRegressionChecks
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }

        nint[] components = [101, 102, 103, 104, 105, 106, 107, 108];
        uint[] entities = [201, 202, 203, 204, 205, 206, 207, 208];
        // Native rendering can run in reverse while logical rows and their number-array IDs do not.
        foreach (var component in components.Reverse())
            Check(EnemyRowBinding.EntityForComponent(components, entities, component) == (uint)(component + 100),
                "Each rendered enemy must bind to its own logical-row entity, regardless of render order");
        nint[] singleComponent = [108, 0, 0, 0, 0, 0, 0, 0];
        uint[] singleEntity = [201, 0, 0, 0, 0, 0, 0, 0];
        Check(EnemyRowBinding.EntityForComponent(singleComponent, singleEntity, 108) == 201,
            "The only visible enemy can occupy the last render node and still use logical row zero");
        Check(EnemyRowBinding.EntityForComponent(components, entities, 0) == 0, "Null components have no entity");
        Check(EnemyRowBinding.EntityForComponent(components, entities, 999) == 0, "Unknown components cannot borrow another enemy's HP");
        Check(EnemyRowBinding.EntityForComponent([101, 101], [201, 202], 101) == 0, "Ambiguous bindings fail closed");
        Check(EnemyRowBinding.EntityForComponent([101, 101], [201, 201], 101) == 201, "An identical duplicate remains unambiguous");
        Check(EnemyRowBinding.EntityForComponent([101, 102], [201], 102) == 0, "Truncated number arrays stay within bounds");
        Check(EnemyRowBinding.EntityForComponent([101], [0], 101) == 0, "An empty entity ID is unavailable");

        var settings = new EnemyHpSettings { DecimalPlaces = 1 };
        var actual = DisplayRules.HpPercent(951234, 1000000)!.Value;
        Check(DisplayRules.HpLabel(actual, 951234, 1000000, settings) == "95.1%",
            "Real HP keeps its fractional precision instead of rounding through the native integer bar");
        Check(DisplayRules.HpLabel(95, null, null, settings, precise: false) == "95%",
            "An integer-only fallback cannot manufacture a .0 suffix");
        settings.DecimalPlaces = 2;
        Check(DisplayRules.HpLabel(actual, 951234, 1000000, settings) == "95.12%", "Two real decimal places are supported");
        Check(DisplayRules.HpLabel(95, null, null, settings, precise: false) == "95%", "The two-decimal option still cannot invent fallback precision");
        settings.DisplayMode = HpDisplayMode.PercentageAndCurrent;
        Check(DisplayRules.HpLabel(95, null, null, settings, precise: false) == "95%", "Combined mode handles an unavailable object without a false HP number");

        var saved = new Vector2(1040, 720);
        foreach (float titleHeight in new[] { 19f, 27f, 38f })
        {
            var folded = SettingsWindowLayout.CollapsedSize(saved, titleHeight);
            Check(folded == new Vector2(saved.X, titleHeight), "A folded window contains exactly the titlebar and retains its width");
            Check(SettingsWindowLayout.CaptureExpanded(true, folded, saved) == saved,
                "An expand click cannot save the current folded height over the expanded dimensions");
        }
        Check(SettingsWindowLayout.CaptureExpanded(false, new(1100, 800), saved) == new Vector2(1100, 800),
            "Resizing an expanded window updates its saved size");
        Check(SettingsWindowLayout.ExpandedSize(new(1040, 27)) == new Vector2(1040, 680),
            "A height corrupted by the former expand bug recovers without losing the saved width");
        Check(SettingsWindowLayout.ExpandedSize(new(float.NaN, float.PositiveInfinity)) == new Vector2(920, 680),
            "Invalid saved dimensions cannot create a broken window");
        for (int i = 0; i < 12; i++)
        {
            var folded = SettingsWindowLayout.CollapsedSize(saved, 27);
            saved = SettingsWindowLayout.CaptureExpanded(true, folded, saved);
            saved = SettingsWindowLayout.CaptureExpanded(false, SettingsWindowLayout.ExpandedSize(saved), saved);
        }
        Check(saved == new Vector2(1040, 720), "Repeated collapse/expand cycles preserve expanded dimensions");
        Console.WriteLine($"Passed {checks} enemy-row HP precision and collapse/expand regression checks.");
    }
}
