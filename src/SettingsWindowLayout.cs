using System.Numerics;

namespace WayneComboTimer;

internal static class SettingsWindowLayout
{
    internal static Vector2 ExpandedSize(Vector2 saved)
        => new(float.IsFinite(saved.X) && saved.X >= 300 ? saved.X : 920,
            float.IsFinite(saved.Y) && saved.Y >= 120 ? saved.Y : 680);

    internal static Vector2 CollapsedSize(Vector2 expanded, float titleHeight)
        => new(ExpandedSize(expanded).X, Math.Max(1, titleHeight));

    // A click changes the state for the NEXT frame. Never save a folded height as the expanded size.
    internal static Vector2 CaptureExpanded(bool collapsedAtFrameStart, Vector2 actual, Vector2 saved)
        => collapsedAtFrameStart ? ExpandedSize(saved) : ExpandedSize(actual);
}
