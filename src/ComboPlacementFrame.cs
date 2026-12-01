using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class ComboPlacementFrame
{
    private bool visible;
    private bool mouseHeld;
    private Vector2 lastPosition, lastTarget, lastSize;

    internal void Reset() { visible = mouseHeld = false; }

    // Only actual mouse-driven movement is returned. HUD rebuilds, scale changes and programmatic
    // placement never write back into the saved offsets.
    internal bool Draw(string title, ref bool unlocked, Vector2 contentMin, Vector2 contentMax, PlacementDragOwner owner, int frameId, out Vector2 delta)
    {
        delta = Vector2.Zero;
        if (!unlocked || !ComboHintLayout.Finite(contentMin) || !ComboHintLayout.Finite(contentMax))
        { Reset(); owner.Release(frameId); return false; }
        var padding = ImGui.GetStyle().WindowPadding;
        float titleHeight = ImGui.GetFrameHeight();
        var content = Vector2.Max(contentMax - contentMin, Vector2.One);
        var target = contentMin - padding - new Vector2(0, titleHeight);
        var size = content + padding * 2 + new Vector2(0, titleHeight);
        size.X = Math.Max(size.X, ImGui.GetFontSize() * 12);
        bool held = owner.Owns(frameId) && mouseHeld && ImGui.IsMouseDown(ImGuiMouseButton.Left);
        bool rebase = !visible || (!held && (target != lastTarget || size != lastSize));
        if (rebase) ImGui.SetNextWindowPos(target, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        var flags = ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBackground;
        if (!owner.AllowsMove(frameId)) flags |= ImGuiWindowFlags.NoMove;
        ImGui.Begin(title, ref unlocked, flags);
        try
        {
            var actual = ImGui.GetWindowPos();
            owner.Claim(frameId, ImGui.IsMouseClicked(ImGuiMouseButton.Left), ImGui.IsWindowHovered());
            bool mouse = owner.Owns(frameId) && ImGui.IsWindowFocused() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            if (visible && !rebase && mouse && unlocked) delta = actual - lastPosition;
            lastPosition = actual; lastTarget = target; lastSize = size; mouseHeld = mouse;
            visible = unlocked;
            var draw = ImGui.GetWindowDrawList();
            draw.AddRect(actual + new Vector2(0, titleHeight), actual + ImGui.GetWindowSize(),
                ImGui.GetColorU32(ImGuiCol.PlotHistogram), 2);
            ImGui.Dummy(content);
            if (ImGui.IsWindowHovered()) ImGui.SetTooltip("Drag the title bar. X locks the position.");
        }
        finally { ImGui.End(); }
        if (!unlocked) { Reset(); owner.Release(frameId); }
        return delta != Vector2.Zero && ComboHintLayout.Finite(delta);
    }
}
