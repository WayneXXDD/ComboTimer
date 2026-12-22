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
            ImGui.TextDisabled(PanelIndex.Themes[c.Panel.Mode]);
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

    private void DrawAppearance()
    {
        if (!ImGui.BeginPopup("##appearance")) return;
        try
        {
            var prefs = c.Panel;
            ImGui.TextDisabled("設定視窗主題");
            for (int i = 0; i < PanelIndex.Themes.Length; i++)
            {
                if (ImGui.RadioButton(PanelIndex.Themes[i], prefs.Mode == i) && prefs.Mode != i)
                {
                    prefs.Theme = i;
                    prefs.AccentRgb = -1;
                    changed();
                }
            }
            if (prefs.Mode == 0) return;
            ImGui.Separator();
            int alpha = prefs.Alpha;
            if (ImGui.SliderInt("不透明度", ref alpha, 65, 100, "%d%%"))
            { prefs.Opacity = Math.Clamp(alpha, 65, 100); changed(); }
            var color = GlassPanel.Rgb(prefs.Accent);
            var rgb = new Vector3(color.X, color.Y, color.Z);
            if (ImGui.ColorEdit3("主題色", ref rgb, ImGuiColorEditFlags.NoInputs))
            { prefs.AccentRgb = GlassPanel.Pack(Vector3.Clamp(rgb, Vector3.Zero, Vector3.One)); changed(); }
            ImGui.SameLine();
            if (ImGui.Button("還原主題色")) { prefs.AccentRgb = -1; changed(); }
            bool enabled = prefs.Motion;
            if (ImGui.Checkbox("切換開關動畫", ref enabled)) { prefs.Motion = enabled; changed(); }
        }
        finally { ImGui.EndPopup(); }
    }
}
