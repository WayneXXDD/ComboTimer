using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

// This scope is used only by the /ct window. No renderer, texture or update subscription.
internal ref struct GlassPanel
{
    private int colors, vars;
    internal readonly bool Active;
    internal readonly Vector4 Accent;
    internal readonly Vector4 Surface;
    internal static Vector4 Rgb(int rgb) => new(((rgb >> 16) & 255) / 255f,
        ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
    internal static int Pack(Vector3 v) => ((int)MathF.Round(v.X * 255) << 16)
        | ((int)MathF.Round(v.Y * 255) << 8) | (int)MathF.Round(v.Z * 255);

    internal GlassPanel(PanelPreferences prefs)
    {
        Active = prefs.Mode != 0;
        Accent = Rgb(prefs.Accent);
        // Keep text and switch highlights readable even with a dark custom accent.
        if (Vector3.Dot(new(Accent.X, Accent.Y, Accent.Z), new(.21f,.72f,.07f)) < .55f)
            Accent = Vector4.Lerp(Accent, Vector4.One, .55f);
        Surface = Rgb(prefs.Mode == 2 ? 0x1b152c : 0x0b1726);
        if (!Active) return;
        try
        {
            var field = Vector4.Lerp(Surface, Accent, .105f);
            var tint = Vector4.Lerp(Surface, Accent, .21f);
            var hover = Vector4.Lerp(Surface, Accent, .32f);
            Color(ImGuiCol.WindowBg, Surface with { W = prefs.Alpha / 100f });
            Color(ImGuiCol.ChildBg, field with { W = .32f });
            Color(ImGuiCol.PopupBg, Surface with { W = .99f });
            Color(ImGuiCol.Text, Rgb(0xf0f6ff));
            Color(ImGuiCol.TextDisabled, Rgb(0xa5b4cb));
            Color(ImGuiCol.Border, Accent with { W = .23f });
            Color(ImGuiCol.Separator, Accent with { W = .2f });
            Color(ImGuiCol.TitleBg, field);
            Color(ImGuiCol.TitleBgActive, tint);
            Color(ImGuiCol.TitleBgCollapsed, field);
            Color(ImGuiCol.FrameBg, field);
            Color(ImGuiCol.FrameBgHovered, tint);
            Color(ImGuiCol.FrameBgActive, hover);
            Color(ImGuiCol.Button, tint);
            Color(ImGuiCol.ButtonHovered, hover);
            Color(ImGuiCol.ButtonActive, Vector4.Lerp(Surface, Accent, .41f));
            Color(ImGuiCol.Header, tint);
            Color(ImGuiCol.HeaderHovered, hover);
            Color(ImGuiCol.HeaderActive, hover);
            Color(ImGuiCol.CheckMark, Accent);
            Color(ImGuiCol.SliderGrab, Accent);
            Color(ImGuiCol.SliderGrabActive, Vector4.One);
            Color(ImGuiCol.ScrollbarBg, Vector4.Zero);
            Color(ImGuiCol.ScrollbarGrab, hover);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 11)); vars++;
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(7, 4)); vars++;
            Var(ImGuiStyleVar.WindowRounding, 12);
            Var(ImGuiStyleVar.ChildRounding, 10);
            Var(ImGuiStyleVar.FrameRounding, 6);
            Var(ImGuiStyleVar.GrabRounding, 6);
            Var(ImGuiStyleVar.PopupRounding, 8);
        }
        catch { Dispose(); throw; }
    }

    private void Color(ImGuiCol index, Vector4 value) { ImGui.PushStyleColor(index, value); colors++; }
    private void Var(ImGuiStyleVar index, float value) { ImGui.PushStyleVar(index, value); vars++; }
    public void Dispose()
    {
        if (vars > 0) ImGui.PopStyleVar(vars);
        if (colors > 0) ImGui.PopStyleColor(colors);
        vars = colors = 0;
    }

    internal readonly void Heading(string text)
    {
        var p = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight() + 6);
        var draw = ImGui.GetWindowDrawList();
        var high = ImGui.GetColorU32(Accent with { W = .19f });
        var low = ImGui.GetColorU32(Accent with { W = 0 });
        if (size.X > 1)
        {
            draw.AddRectFilledMultiColor(p, p + size, high, low, low, high);
            draw.AddRectFilled(p, p + new Vector2(3, size.Y), ImGui.GetColorU32(Accent), 2);
            draw.AddLine(p, p + new Vector2(size.X,0), ImGui.GetColorU32(Accent with { W = .22f }));
        }
        ImGui.SetCursorScreenPos(p + new Vector2(10, 3));
        ImGui.AlignTextToFramePadding();
        ImGui.TextWrapped(text);
        ImGui.Spacing();
    }

    internal readonly bool Switch(ref bool enabled, ref float position, bool animate, bool first)
    {
        float h = ImGui.GetTextLineHeight(), w = 1.88f * h;
        var p = ImGui.GetCursorScreenPos();
        bool clicked = ImGui.InvisibleButton("##enabled", new Vector2(w, ImGui.GetFrameHeight()));
        if (clicked) enabled = !enabled;
        if (!ImGui.IsItemVisible()) { position = enabled ? 1 : 0; return clicked; }
        if (position != (enabled ? 1 : 0))
            position = PanelIndex.Step(position, enabled, ImGui.GetIO().DeltaTime, animate && !first);
        var draw = ImGui.GetWindowDrawList();
        p.Y += (ImGui.GetFrameHeight() - h) / 2;
        var fill = Vector4.Lerp(Rgb(0x495670), Accent, position);
        if (ImGui.IsItemHovered()) fill = Vector4.Lerp(fill, Vector4.One, .15f);
        draw.AddRectFilled(p, p + new Vector2(w,h), ImGui.GetColorU32(fill), h / 2);
        draw.AddCircleFilled(p + new Vector2(h / 2 + position * (w - h), h / 2),
            h * .36f, ImGui.GetColorU32(position > .5f ? Surface : Vector4.One), 16);
        return clicked;
    }
}
