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
        Surface = Rgb(prefs.Background);
        // Maintain a dark underlay for the light labels, including user-defined tints.
        float luma = Surface.X * .21f + Surface.Y * .72f + Surface.Z * .07f;
        if (luma > .28f) Surface = (Surface * (.28f / luma)) with { W = 1 };
        if (!Active) return;
        try
        {
            var field = Vector4.Lerp(Surface, Accent, .105f);
            var tint = Vector4.Lerp(Surface, Accent, .21f);
            var hover = Vector4.Lerp(Surface, Accent, .32f);
            Color(ImGuiCol.WindowBg, Surface with { W = prefs.Alpha / 100f });
            Color(ImGuiCol.ChildBg, field with { W = .09f });
            Color(ImGuiCol.PopupBg, Surface with { W = .99f });
            Color(ImGuiCol.Text, Rgb(0xf0f6ff));
            Color(ImGuiCol.TextDisabled, Rgb(0xa5b4cb));
            Color(ImGuiCol.Border, Rgb(prefs.Border) with { W = .45f });
            Color(ImGuiCol.Separator, Accent with { W = .2f });
            Color(ImGuiCol.TitleBg, field);
            Color(ImGuiCol.TitleBgActive, tint with { W = .84f });
            Color(ImGuiCol.TitleBgCollapsed, field);
            Color(ImGuiCol.FrameBg, Surface with { W = .56f });
            Color(ImGuiCol.FrameBgHovered, tint);
            Color(ImGuiCol.FrameBgActive, hover);
            Color(ImGuiCol.Button, Accent with { W = .21f });
            Color(ImGuiCol.ButtonHovered, hover);
            Color(ImGuiCol.ButtonActive, Vector4.Lerp(Surface, Accent, .41f));
            Color(ImGuiCol.Header, Accent with { W = .185f });
            Color(ImGuiCol.HeaderHovered, hover);
            Color(ImGuiCol.HeaderActive, hover);
            Color(ImGuiCol.CheckMark, Accent);
            Color(ImGuiCol.SliderGrab, Accent);
            Color(ImGuiCol.SliderGrabActive, Vector4.One);
            Color(ImGuiCol.ScrollbarBg, Vector4.Zero);
            Color(ImGuiCol.ScrollbarGrab, hover);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 11)); vars++;
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(7, 4)); vars++;
            Var(ImGuiStyleVar.WindowRounding, prefs.Radius);
            Var(ImGuiStyleVar.ChildRounding, Math.Max(0, prefs.Radius - 2));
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

    internal readonly void DrawFinish(PanelPreferences prefs)
    {
        float tint = prefs.Tint, shine = prefs.Shine;
        if (tint == 0 && shine == 0) return;
        var draw = ImGui.GetWindowDrawList();
        var p = ImGui.GetWindowPos();
        var q = p + ImGui.GetWindowSize();
        float inset = Math.Max(4, prefs.Radius * .32f);
        var start = p + new Vector2(inset, ImGui.GetFrameHeight() + 1);
        var end = q - new Vector2(inset);
        if (end.X <= start.X || end.Y <= start.Y) return;
        draw.PushClipRect(p, q, false);
        try
        {
            if (tint > 0)
            {
                var light = prefs.Mode == PanelIndex.Frost && prefs.AccentRgb == -1 ? Rgb(0x96ceff) : Accent;
                var middle = Vector4.Lerp(light, Vector4.One, .25f);
                draw.AddRectFilledMultiColor(start, end,
                    ImGui.GetColorU32(light with { W = .188f * tint }),
                    ImGui.GetColorU32(middle with { W = .098f * tint }),
                    ImGui.GetColorU32(light with { W = .039f * tint }), 0x00ffffffu);
            }
            if (shine > 0)
            {
                float side = Math.Max(2, prefs.Radius);
                draw.AddLine(p + new Vector2(side, 1), new Vector2(q.X - side, p.Y + 1),
                    ImGui.GetColorU32(new Vector4(.88f, .96f, 1, shine)), 1);
                draw.AddLine(start, new Vector2(end.X, start.Y),
                    ImGui.GetColorU32(Vector4.One with { W = .54f * shine }), 1);
                if (prefs.Mode != PanelIndex.Frost)
                    draw.AddRectFilledMultiColor(start, new Vector2(end.X, Math.Min(end.Y, start.Y + 76)),
                        ImGui.GetColorU32(Vector4.One with { W = .19f * shine }),
                        ImGui.GetColorU32(Vector4.One with { W = .05f * shine }), 0x00ffffffu, 0x00ffffffu);
            }
        }
        finally { draw.PopClipRect(); }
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
