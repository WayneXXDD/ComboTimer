using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed partial class SettingsUi
{
    private const int Count = FeatureCategories.FateItemSubmit + 1;
    private readonly string[] labels = new string[Count], index = new string[Count];
    private readonly bool[] drawn = new bool[Count], matches = new bool[Count];
    private readonly float[] switches = new float[Count];
    private bool showList, resetList, searching, enabledOnly;
    private int lastPage = -1;
    private string query = "";

    private void SelectPage(int id)
    {
        selected = (uint)id < Count && labels[id] != null ? id : 0;
        showList = false;
    }

    private void Filter(string value)
    {
        query = value;
        var words = value.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        searching = words.Length > 0;
        if (searching)
            foreach (var category in FeatureCategories.All)
                foreach (int id in category.Features) matches[id] = PanelIndex.Match(index[id], words);
        resetList = true;
    }

    private bool DrawSidebar(float scale, GlassPanel glass)
    {
        var available = ImGui.GetContentRegionAvail();
        float unit = Math.Max(scale, ImGui.GetTextLineHeight() / 17f);
        bool narrow = available.X < 650 * unit;
        if (narrow)
        {
            if (ImGui.Button(showList ? "返回" : "功能")) showList = !showList;
            ImGui.SameLine();
        }
        if (ImGui.Button("外觀")) ImGui.OpenPopup("##appearance");
        DrawAppearance();
        bool list = narrow && showList;
        float width = glass.Active ? Math.Min(320 * unit, available.X * .39f) : Math.Min(290 * scale, available.X * .44f);
        if (selected < Names.Length && !list && ImGui.GetContentRegionAvail().X > 130 * unit)
        {
            ImGui.SameLine();
            if (ImGui.Button("匯入原設定"))
            {
                Array.Clear(importSelection);
                importSelection[selected] = true;
                importPreview = null; importMessage = ""; requestImport = true;
            }
        }
        if (!narrow)
        {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(PanelIndex.Palettes[c.Panel.Mode].Name);
            ImGui.SameLine();
            if (ImGui.Checkbox("只看已啟用", ref enabledOnly)) resetList = true;
        }
        if (narrow && !list) return true;
        if (narrow && list && available.X > 235 * unit)
        {
            ImGui.SameLine();
            if (ImGui.Checkbox("已啟用", ref enabledOnly)) resetList = true;
        }

        bool visible = ImGui.BeginChild("navigation", new Vector2(narrow ? 0 : width, 0), true,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            if (visible)
            {
                bool room = ImGui.GetContentRegionAvail().Y > ImGui.GetFrameHeightWithSpacing() * 2;
                if (room)
                {
                    bool clear = query.Length > 0;
                    ImGui.SetNextItemWidth(clear ? -ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.X : -1);
                    if (ImGui.InputTextWithHint("##filter", "搜尋功能 / Search", ref query, 96)) Filter(query);
                    if (clear)
                    {
                        ImGui.SameLine();
                        if (ImGui.Button("X##clear", new Vector2(ImGui.GetFrameHeight()))) Filter("");
                    }
                }
                bool rows = ImGui.BeginChild("modules", Vector2.Zero, false);
                try
                {
                    if (rows)
                    {
                        if (resetList) { ImGui.SetScrollY(0); resetList = false; }
                        int count = 0;
                        bool filtered = searching || enabledOnly;
                        foreach (var category in FeatureCategories.All)
                        {
                            if (!filtered && !ImGui.CollapsingHeader(category.Name, ImGuiTreeNodeFlags.DefaultOpen)) continue;
                            bool first = true;
                            foreach (int id in category.Features)
                            {
                                if (searching && !matches[id]) continue;
                                bool enabled = EnabledForList(id);
                                if (enabledOnly && !enabled) continue;
                                if (filtered && first) ImGui.TextDisabled(category.Name);
                                first = false;
                                DrawFeatureEntry(id, enabled, glass);
                                count++;
                            }
                            if (!first) ImGui.Spacing();
                        }
                        if (filtered && count == 0) ImGui.TextDisabled("找不到符合的功能");
                    }
                }
                finally { ImGui.EndChild(); }
            }
        }
        finally { ImGui.EndChild(); }
        if (!narrow) ImGui.SameLine();
        return !list;
    }

    private static bool EditRgb(string label, int value, out int result)
    {
        var color = GlassPanel.Rgb(value);
        var rgb = new Vector3(color.X, color.Y, color.Z);
        result = value;
        if (!ImGui.ColorEdit3(label, ref rgb, ImGuiColorEditFlags.NoInputs)) return false;
        result = GlassPanel.Pack(Vector3.Clamp(rgb, Vector3.Zero, Vector3.One));
        return true;
    }

    private void DrawAppearance()
    {
        if (!ImGui.BeginPopup("##appearance")) return;
        try
        {
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
            ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(.78f, .85f, .94f, .52f));
            ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(.15f, .20f, .28f, 1));
            ImGui.PushStyleColor(ImGuiCol.SliderGrab, new Vector4(.25f, .42f, .56f, 1));
            ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, new Vector4(.25f, .48f, .62f, 1));
            try { DrawAppearanceOptions(); }
            finally { ImGui.PopStyleColor(4); ImGui.PopStyleVar(); }
        }
        finally { ImGui.EndPopup(); }
    }

    private void DrawAppearanceOptions()
    {
        var prefs = c.Panel;
        ImGui.TextDisabled("設定視窗主題");
        foreach (int i in PanelIndex.MenuOrder)
        {
            if (ImGui.RadioButton(PanelIndex.Palettes[i].Name, prefs.Mode == i) && prefs.Mode != i)
            {
                prefs.Select(i);
                changed();
            }
        }
        if (prefs.Mode == 0) return;
        ImGui.Separator();
        ImGui.TextDisabled("切換配色會套用該主題預設值");
        int alpha = prefs.Alpha, shine = prefs.Reflection, gradient = prefs.Gradient, radius = prefs.Radius;
        ImGui.PushItemWidth(175 * ImGui.GetIO().FontGlobalScale);
        try
        {
            if (ImGui.SliderInt("不透明度", ref alpha, 40, 100, "%d%%"))
            { prefs.Opacity = Math.Clamp(alpha, 40, 100); changed(); }
            if (ImGui.SliderInt("玻璃反光", ref shine, 0, 100, "%d%%"))
            { prefs.Reflection = Math.Clamp(shine, 0, 100); changed(); }
            if (ImGui.SliderInt("漸層強度", ref gradient, 0, 100, "%d%%"))
            { prefs.Gradient = Math.Clamp(gradient, 0, 100); changed(); }
            if (ImGui.SliderInt("面板圓角", ref radius, 0, 20))
            { prefs.Rounding = Math.Clamp(radius, 0, 20); changed(); }
        }
        finally { ImGui.PopItemWidth(); }
        if (EditRgb("主題色", prefs.Accent, out int accent)) { prefs.AccentRgb = accent; changed(); }
        if (EditRgb("背景色", prefs.Background, out int bg)) { prefs.BackgroundRgb = bg; changed(); }
        if (EditRgb("外框色", prefs.Border, out int border)) { prefs.BorderRgb = border; changed(); }
        if (ImGui.Button("還原此主題")) { prefs.Select(prefs.Mode); changed(); }
        bool enabled = prefs.Motion;
        if (ImGui.Checkbox("切換開關動畫", ref enabled)) { prefs.Motion = enabled; changed(); }
    }
}
