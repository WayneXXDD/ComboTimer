using System.Numerics;

namespace WayneComboTimer;

public sealed class NextComboSettings
{
    public bool Enabled { get; set; } = true;
    // Offset is relative to the old countdown's center, in native HUD coordinates.
    public Vector2 Offset { get; set; } = new(-205, -180);
    public float IconSize { get; set; } = 72;
    public float IconGap { get; set; } = 8;
    public float TimerGap { get; set; } = 8;
}

internal readonly record struct ComboHintGeometry(Vector2 Timer, Vector2 IconTop, int Rows, float Size, float Gap)
{
    internal Vector2 Icon(int index, int count) => IconTop + new Vector2(0, (Rows - count + index) * (Size + Gap));
}

internal static class ComboHintLayout
{
    internal static ComboHintGeometry Calculate(Vector2 oldTimer, NextComboSettings settings, int count)
    {
        float size = float.IsFinite(settings.IconSize) ? Math.Clamp(settings.IconSize, 16, 128) : 72;
        float gap = float.IsFinite(settings.IconGap) ? Math.Clamp(settings.IconGap, 0, 40) : 8;
        float timerGap = float.IsFinite(settings.TimerGap) ? Math.Clamp(settings.TimerGap, 0, 80) : 8;
        var offset = float.IsFinite(settings.Offset.X) && float.IsFinite(settings.Offset.Y) ? settings.Offset : new Vector2(-205, -180);
        int rows = Math.Max(2, Math.Clamp(count, 0, 8));
        var center = oldTimer + new Vector2(100, 0) + offset;
        return new(center + new Vector2(-100, 2 * size + gap + timerGap),
            center - new Vector2(size / 2, (rows - 2) * (size + gap)), rows, size, gap);
    }
}
