using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class ComboPlacementFrame
{
    private bool mouseHeld;

    internal void Reset() => mouseHeld = false;

    // The transparent hit area follows the visible HUD. Only an owned mouse drag writes a delta;
    // HUD rebuilds, scale changes and programmatic placement never write into saved offsets.
    internal bool Draw(string id, bool unlocked, Vector2 contentMin, Vector2 contentMax,
        PlacementDragOwner owner, int frameId, out Vector2 delta, bool outline = false)
    {
        delta = Vector2.Zero;
        if (!unlocked || !ComboHintLayout.Finite(contentMin) || !ComboHintLayout.Finite(contentMax))
        { Reset(); owner.Release(frameId); return false; }
        var size = Vector2.Max(contentMax - contentMin, Vector2.One);
        ImGui.SetNextWindowPos(contentMin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;
        ImGui.Begin(id, flags);
        try
        {
            ImGui.SetCursorPos(Vector2.Zero);
            ImGui.InvisibleButton("##drag", size);
            owner.Claim(frameId, ImGui.IsMouseClicked(ImGuiMouseButton.Left), ImGui.IsItemHovered());
            bool active = owner.Owns(frameId) && ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            // Ignore activation: its MouseDelta may include travel from before the initial press.
            if (active && mouseHeld) delta = ImGui.GetIO().MouseDelta;
            mouseHeld = active;
            if (outline)
                ImGui.GetWindowDrawList().AddRect(contentMin, contentMin + size,
                    ImGui.GetColorU32(ImGuiCol.PlotHistogram), 2);
        }
        finally { ImGui.End(); ImGui.PopStyleVar(3); }
        return delta != Vector2.Zero && ComboHintLayout.Finite(delta);
    }
}
