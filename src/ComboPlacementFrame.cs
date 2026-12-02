using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class ComboPlacementFrame
{
    private bool mouseHeld;

    internal void Reset() => mouseHeld = false;

    internal static void DrawSharedFrame(Vector2 min, Vector2 max, float scale,
        Vector2? clearMin = null, Vector2? clearMax = null)
    {
        var draw = ImGui.GetBackgroundDrawList();
        uint fill = ImGui.GetColorU32(new Vector4(10 / 255f, 12 / 255f, 14 / 255f, .62f));
        float radius = 6 * scale;
        if (clearMin is { } a && clearMax is { } b)
        {
            // Native countdown glyphs render below ImGui. Shade the frame padding only,
            // so editing never covers or recolors the original game text.
            FillBand(min, new(max.X, a.Y));
            FillBand(new(min.X, b.Y), max);
            FillBand(new(min.X, a.Y), new(a.X, b.Y));
            FillBand(new(b.X, a.Y), new(max.X, b.Y));
        }
        else draw.AddRectFilled(min, max, fill, radius);
        draw.AddRect(min, max, ImGui.GetColorU32(new Vector4(189 / 255f, 167 / 255f, 116 / 255f, .85f)), radius);

        void FillBand(Vector2 from, Vector2 to)
        {
            if (to.X <= from.X || to.Y <= from.Y) return;
            draw.PushClipRect(from, to, true);
            draw.AddRectFilled(min, max, fill, radius);
            draw.PopClipRect();
        }
    }

    // Only an owned mouse drag writes a delta. The separate X locks this region;
    // HUD rebuilds, scale changes and programmatic placement never write saved offsets.
    internal bool Draw(string id, ref bool unlocked, Vector2 contentMin, Vector2 contentMax,
        PlacementDragOwner owner, int frameId, out Vector2 delta, float scale)
    {
        delta = Vector2.Zero;
        if (!unlocked || !ComboHintLayout.Finite(contentMin) || !ComboHintLayout.Finite(contentMax))
        { Reset(); owner.Release(frameId); return false; }
        var size = Vector2.Max(contentMax - contentMin, Vector2.One);
        float closeSize = Math.Max(24 * scale, 24);
        float closeGap = Math.Max(4 * scale, 2);
        // Keep the complete lock button visible even when the countdown frame is narrower.
        var windowMin = new Vector2(Math.Min(contentMin.X, contentMax.X - closeSize), contentMin.Y - closeSize - closeGap);
        ImGui.SetNextWindowPos(windowMin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(Vector2.Max(contentMax - windowMin, Vector2.One), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;
        ImGui.Begin(id, flags);
        try
        {
            var closeMin = new Vector2(contentMax.X - closeSize, windowMin.Y);
            ImGui.SetCursorScreenPos(closeMin);
            bool close = ImGui.InvisibleButton("##lock", new Vector2(closeSize));
            bool overClose = ImGui.IsItemHovered();
            owner.Claim(frameId, ImGui.IsMouseClicked(ImGuiMouseButton.Left), overClose);
            uint color = ImGui.GetColorU32(Vector4.One);
            var inset = new Vector2(closeSize * .22f);
            var closeMax = closeMin + new Vector2(closeSize);
            var draw = ImGui.GetWindowDrawList();
            float rounding = closeSize * .22f;
            uint background = ImGui.GetColorU32(overClose ? new Vector4(.22f, .18f, .10f, .98f) : new Vector4(.04f, .05f, .07f, .95f));
            uint border = ImGui.GetColorU32(overClose ? new Vector4(1, .87f, .55f, 1) : new Vector4(.80f, .71f, .49f, 1));
            draw.AddRectFilled(closeMin, closeMax, background, rounding);
            draw.AddRect(closeMin + new Vector2(.5f), closeMax - new Vector2(.5f), border, rounding);
            float thickness = Math.Max(2.5f * scale, 2.5f);
            draw.AddLine(closeMin + inset, closeMax - inset, color, thickness);
            draw.AddLine(new(closeMin.X + inset.X, closeMax.Y - inset.Y),
                new(closeMax.X - inset.X, closeMin.Y + inset.Y), color, thickness);
            if (close && owner.AllowsMove(frameId))
            { unlocked = false; Reset(); owner.Release(frameId); return false; }

            ImGui.SetCursorScreenPos(contentMin);
            ImGui.InvisibleButton("##drag", size);
            owner.Claim(frameId, ImGui.IsMouseClicked(ImGuiMouseButton.Left), ImGui.IsItemHovered());
            bool active = owner.Owns(frameId) && ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            // Ignore activation: its MouseDelta may include travel before the initial press.
            if (active && mouseHeld) delta = ImGui.GetIO().MouseDelta;
            mouseHeld = active;
        }
        finally { ImGui.End(); ImGui.PopStyleVar(3); }
        return delta != Vector2.Zero && ComboHintLayout.Finite(delta);
    }
}
