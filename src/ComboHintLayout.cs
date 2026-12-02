using System.Numerics;

namespace WayneComboTimer;

public sealed class NextComboSettings
{
    public bool Enabled { get; set; } = true;
    public bool FrameEnabled { get; set; } = true;
    // Legacy anchor settings remain for migration and for the default icon layout.
    public Vector2 Offset { get; set; } = new(-205, -180);
    public float IconSize { get; set; } = 72;
    public float IconGap { get; set; } = 8;
    public float TimerGap { get; set; } = 8;
    public Vector2? IconAnchor { get; set; }
    public Vector2 CountdownOffset { get; set; }
}

internal readonly record struct ComboHintGeometry(Vector2 Timer, Vector2 IconTop, int Rows, float Size, float Gap)
{
    internal Vector2 Icon(int index, int count) => IconTop + new Vector2(0, (Rows - count + index) * (Size + Gap));
}

internal static class ComboHintLayout
{
    internal static bool Finite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);

    internal static Vector2 LegacyIconAnchor(Vector2 oldTimer, NextComboSettings settings)
        => oldTimer + new Vector2(100, 0) + (Finite(settings.Offset) ? settings.Offset : new Vector2(-205, -180));

    internal static void InitializePlacement(Vector2 oldTimer, NextComboSettings settings)
    {
        if (settings.IconAnchor is not { } anchor || !Finite(anchor))
            settings.IconAnchor = LegacyIconAnchor(oldTimer, settings);
        if (!Finite(settings.CountdownOffset)) settings.CountdownOffset = Vector2.Zero;
    }

    internal static ComboHintGeometry Calculate(Vector2 oldTimer, NextComboSettings settings, int count)
    {
        float size = float.IsFinite(settings.IconSize) ? Math.Clamp(settings.IconSize, 16, 128) : 72;
        float gap = float.IsFinite(settings.IconGap) ? Math.Clamp(settings.IconGap, 0, 40) : 8;
        var anchor = settings.IconAnchor is { } saved && Finite(saved) ? saved : LegacyIconAnchor(oldTimer, settings);
        var timerOffset = Finite(settings.CountdownOffset) ? settings.CountdownOffset : Vector2.Zero;
        int rows = Math.Max(2, Math.Clamp(count, 0, 8));
        return new(oldTimer + timerOffset,
            anchor - new Vector2(size / 2, (rows - 2) * (size + gap)), rows, size, gap);
    }

    internal static Vector2 ToScreen(Vector2 local, Vector2 rootScreen, float scale, Vector2 viewport)
        => viewport + rootScreen + local * scale;

    internal static Vector2 ScreenDrag(Vector2 delta, float scale)
        => Finite(delta) && float.IsFinite(scale) && scale > 0 ? delta / scale : Vector2.Zero;

    // Both icon-on and icon-off modes keep Simple Tweaks' original native text box and font.
    internal const ushort NativeTextHeight = 14;
    internal static (float Top, float Height) CountdownBounds(int fontSize, bool noComboText)
    {
        float height = Math.Clamp(fontSize, 6, 255) * (noComboText ? 1 : 2);
        return ((NativeTextHeight - height) / 2, height);
    }
}
