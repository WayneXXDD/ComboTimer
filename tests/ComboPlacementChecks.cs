using System.Numerics;
using System.Text.Json;
using WayneComboTimer;

internal static class ComboPlacementChecks
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
        static bool Near(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < .001f;
        var original = new Vector2(321, 456);
        var settings = new NextComboSettings { Offset = new(-188, -172), IconSize = 64, IconGap = 6 };
        var before = ComboHintLayout.Calculate(original, settings, 2);
        ComboHintLayout.InitializePlacement(original, settings);
        var migrated = ComboHintLayout.Calculate(original, settings, 2);
        Check(migrated.IconTop == before.IconTop, "Upgrading preserves the user's current icon position");
        Check(migrated.Timer == original, "The default countdown uses the saved countdown position");
        Check(settings.IconAnchor == original + new Vector2(100, 0) + settings.Offset,
            "The old custom icon anchor migrates exactly once");

        var oldIcons = migrated.IconTop;
        var dragIcons = new Vector2(123, -87);
        settings.IconAnchor += ComboHintLayout.ScreenDrag(dragIcons, 1.5f);
        var iconsMoved = ComboHintLayout.Calculate(original, settings, 2);
        Check(Near((iconsMoved.IconTop - oldIcons) * 1.5f, dragIcons), "An icon-frame drag follows screen pixels at 150 percent HUD scale");
        Check(iconsMoved.Timer == migrated.Timer, "Dragging icons does not move the countdown");

        var dragTimer = new Vector2(-94, 51);
        settings.CountdownOffset += ComboHintLayout.ScreenDrag(dragTimer, 1.25f);
        var timerMoved = ComboHintLayout.Calculate(original, settings, 2);
        Check(Near((timerMoved.Timer - migrated.Timer) * 1.25f, dragTimer), "Countdown dragging converts 125 percent HUD scale correctly");
        Check(timerMoved.IconTop == iconsMoved.IconTop, "Dragging the countdown does not move the icons");
        for (int i = 0; i < 10; i++)
        {
            settings.Enabled = !settings.Enabled;
            Check(ComboHintLayout.Calculate(original, settings, 2).Timer == timerMoved.Timer,
                "Repeated icon visibility changes never change the saved countdown position");
        }
        var shiftedLegacy = ComboHintLayout.Calculate(original + new Vector2(70, 20), settings, 2);
        Check(shiftedLegacy.IconTop == timerMoved.IconTop, "Changing a legacy countdown offset cannot move the separately saved icons");
        Check(shiftedLegacy.Timer == timerMoved.Timer + new Vector2(70, 20), "The existing original countdown offset remains usable");

        var serialized = JsonSerializer.Serialize(settings, new JsonSerializerOptions { IncludeFields = true });
        var reloaded = JsonSerializer.Deserialize<NextComboSettings>(serialized, new JsonSerializerOptions { IncludeFields = true }) ?? throw new JsonException();
        ComboHintLayout.InitializePlacement(original, reloaded);
        Check(ComboHintLayout.Calculate(original, reloaded, 2) == timerMoved, "Both independent positions survive settings round-trip and reload");
        var saved = reloaded.IconAnchor;
        ComboHintLayout.InitializePlacement(new(999, 888), reloaded);
        Check(reloaded.IconAnchor == saved, "Normalization cannot overwrite a position that was already dragged");

        foreach (float scale in new[] { .75f, 1f, 1.25f, 1.5f, 2f })
            Check(Near(ComboHintLayout.ScreenDrag(new(137, -93), scale) * scale, new(137, -93)),
                "Screen-to-HUD conversion does not drift with scale");
        Check(ComboHintLayout.ScreenDrag(new(float.NaN, 1), 1) == Vector2.Zero, "Invalid mouse input cannot corrupt saved positions");
        Check(ComboHintLayout.ScreenDrag(new(1, 2), 0) == Vector2.Zero, "An invalid scale cannot divide by zero");
        foreach (int font in new[] { 12, 17, 32, 64 })
        foreach (bool noComboText in new[] { false, true })
        {
            var bounds = ComboHintLayout.CountdownBounds(font, noComboText);
            Check(bounds.Top + bounds.Height / 2 == 7,
                "Every font size and line count stays centered on the original native text box");
        }
        var invalid = new NextComboSettings { IconAnchor = new(float.NaN, 0), CountdownOffset = new(float.PositiveInfinity, 0) };
        ComboHintLayout.InitializePlacement(original, invalid);
        Check(ComboHintLayout.Finite(invalid.IconAnchor!.Value) && invalid.CountdownOffset == Vector2.Zero,
            "Malformed saved placement values recover safely");
        Console.WriteLine($"Passed {checks} independent icon/countdown placement, migration, visibility, native-text bounds and scaled-drag checks.");
    }
}
