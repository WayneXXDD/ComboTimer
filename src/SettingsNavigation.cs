using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed partial class SettingsUi
{
    private const int Count = FeatureCategories.Last + 1;
    private readonly string[] labels = new string[Count], index = new string[Count];
    private readonly bool[] drawn = new bool[Count * 2], matches = new bool[Count];
    private readonly float[] switches = new float[Count * 2];
    private bool showList, resetList, searching, enabledOnly;
    private int lastPage = -1;
    private string query = "";

    private void SelectPage(int id)
    {
        selected = (uint)id < Count && labels[id] != null ? id : 0;
        for (int i = 0; i < FeatureCategories.All.Count; i++)
            if (FeatureCategories.All[i].Features.Contains(selected)) categoryId = i;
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
            DrawAppearanceOptions();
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
