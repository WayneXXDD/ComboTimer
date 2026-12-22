using System.Globalization;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using TerritoryType = Lumina.Excel.Sheets.TerritoryType;

namespace WayneComboTimer;

internal sealed class MovementSpeedUi(
    MovementSpeedSettings settings, MovementSpeedController controller, Action changed, IDataManager data)
{
    internal bool Enabled => settings.Enabled;
    internal bool Blocked => controller.Blocked;
    internal string? BlockReason => controller.BlockReason;
    internal void SetEnabled(bool enabled) => controller.SetEnabled(enabled);

    private static bool Multiplier(string label, ref float value)
    {
        float h = ImGui.GetTextLineHeight();
        float width = ImGui.GetContentRegionAvail().X;
        ImGui.PushID(label);
        try
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(label);
            bool edited = false;
            if (width >= 23 * h)
            {
                ImGui.SameLine(8 * h);
                var start = ImGui.GetCursorScreenPos();
                float span = ImGui.GetContentRegionAvail().X - 9 * h - ImGui.GetStyle().ItemSpacing.X;
                float y = start.Y + ImGui.GetFrameHeight()/2;
                ImGui.SetNextItemWidth(span);
                ImGui.PushStyleColor(ImGuiCol.FrameBg, 0u);
                ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, 0u);
                ImGui.PushStyleColor(ImGuiCol.FrameBgActive, 0u);
                ImGui.PushStyleColor(ImGuiCol.SliderGrab, 0u);
                ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, 0u);
                try
                {
                    float fine = value;
                    edited = ImGui.SliderFloat("##fine", ref fine, .5f, 1.75f, "", ImGuiSliderFlags.NoInput);
                    if (edited) value = MathF.Round(fine, 2);
                }
                finally { ImGui.PopStyleColor(5); }
                float pad = ImGui.GetStyle().GrabMinSize / 2 + 2;
                var left = new System.Numerics.Vector2(start.X+pad,y);
                var right = new System.Numerics.Vector2(start.X+span-pad,y);
                var thumb = System.Numerics.Vector2.Lerp(left,right,Math.Clamp((value-.5f)/1.25f,0,1));
                var d = ImGui.GetWindowDrawList();
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("滑桿微調 0.50 到 1.75，右側可輸入完整範圍 0.01 到 10.00");
                d.AddLine(left,right,ImGui.GetColorU32(ImGuiCol.TextDisabled),h*.26f);
                d.AddLine(left,thumb,ImGui.GetColorU32(ImGuiCol.SliderGrab),h*.3f);
                d.AddCircleFilled(thumb, h*(ImGui.IsItemHovered() ? .49f : .42f), ImGui.GetColorU32(ImGuiCol.SliderGrab), 20);
                d.AddCircle(thumb,h*.42f,ImGui.GetColorU32(ImGuiCol.Text),20);
                ImGui.SameLine();
            }
            else if (width > 16*h) ImGui.SameLine(7*h);
            ImGui.SetNextItemWidth(Math.Min(9*h,Math.Max(1,ImGui.GetContentRegionAvail().X)));
            return ImGui.InputFloat("##number",ref value,.01f,.1f,"%.2f") || edited;
        }
        finally { ImGui.PopID(); }
    }

    internal void Draw(GlassPanel glass)
    {
        var status = controller.Status;
        System.Numerics.Vector4? tint = status switch
        {
            MovementSpeedController.ExcludedStatus => new(1f, .43f, .43f, 1f),
            MovementSpeedController.AppliedStatus => new(.38f, 1f, .65f, 1f),
            _ => null,
        };
        if (tint is { } color) ImGui.PushStyleColor(ImGuiCol.Text, color);
        try { ImGui.TextWrapped(status); }
        finally { if (tint.HasValue) ImGui.PopStyleColor(); }
        ImGui.Separator();
        ImGui.TextColored(ImGui.GetStyle().Colors[(int)ImGuiCol.CheckMark], "倍率設定");
        ImGui.Spacing();
        float normal = settings.DefaultMultiplier;
        float combat = settings.CombatMultiplier;
        float duty = settings.DutyMultiplier;
        if (Multiplier("預設倍率", ref normal))
        {
            settings.DefaultMultiplier = MovementSpeedRules.Normalize(normal);
            changed();
        }
        if (Multiplier("戰鬥中倍率", ref combat))
        {
            settings.CombatMultiplier = MovementSpeedRules.Normalize(combat);
            changed();
        }
        if (Multiplier("任務內倍率", ref duty))
        {
            settings.DutyMultiplier = MovementSpeedRules.Normalize(duty);
            changed();
        }
        bool notify = settings.NotifyChat;
        if (ImGui.Checkbox("聊天框提示移速變更", ref notify))
        { settings.NotifyChat = notify; changed(); }
        ImGui.Spacing();
        if (controller.HasTemporary && ImGui.Button("清除臨時倍率，回到自動"))
            controller.ClearTemporary();
        if (controller.Faulted && ImGui.Button("重試移速掛鉤"))
            controller.RequestRetry();

        DrawExclusions(glass);
        ImGui.Separator();
        if (!ImGui.CollapsingHeader("倍率說明與巨集指令")) return;
        if (ImGui.Button("三種倍率回到 1.00"))
        {
            settings.DefaultMultiplier = settings.CombatMultiplier = settings.DutyMultiplier = 1f;
            changed();
        }
        ImGui.TextWrapped("1.00 保留遊戲原本的速度計算。副本或 PvP 對戰內全程使用任務內倍率，包含戰鬥中。");
        ImGui.TextWrapped("任務外：進入戰鬥用戰鬥中倍率，其他時間用預設倍率。狼獄停船場不會只因是 PvP 區域就套用任務內倍率。");
        ImGui.TextWrapped("臨時指令優先於三種設定；切換區域、登出或重載插件會清除臨時倍率。");
        ImGui.Separator();
        ImGui.TextUnformatted("目前模式: " + controller.Mode);
        ImGui.TextUnformatted("選定倍率: " + controller.SelectedMultiplier.ToString("F2", CultureInfo.InvariantCulture) + "x");
        ImGui.TextUnformatted("巨集指令");
        Command("/ctspeed 1", "臨時使用遊戲原本速度");
        Command("/ctspeed 1.10", "臨時使用 1.10 倍率");
        Command("/ctspeed auto", "回到預設 / 戰鬥 / 任務內自動判斷");
        Command("/ctspeed toggle", "切換功能開關");
        Command("/ctspeed off", "關閉並清除臨時倍率");
        Command("/ctspeed status", "顯示目前狀態");
        ImGui.TextWrapped("數字指令及 auto 會開啟此功能。臨時倍率不會覆蓋上面的已儲存設定。");
    }

    private string territoryInput = "";
    private string? notice;
    private readonly Dictionary<uint, string> names = new();

    private string TerritoryName(uint id)
    {
        if (names.TryGetValue(id, out var label)) return label;
        var row = data.GetExcelSheet<TerritoryType>().GetRowOrDefault(id);
        var name = row?.PlaceName.ValueNullable?.Name.ToString();
        return names[id] = string.IsNullOrWhiteSpace(name) ? $"ID {id}" : $"{id}  {name}";
    }

    private void AddTerritory(uint id)
    {
        if (id == 0 || data.GetExcelSheet<TerritoryType>().GetRowOrDefault(id) is null)
        {
            notice = "請輸入有效的區域 ID (Territory ID)。";
            return;
        }
        if (!settings.AddTerritory(id))
        {
            notice = $"{id} 已在黑名單內。";
            return;
        }
        controller.ExclusionsChanged();
        notice = null;
        territoryInput = "";
    }

    private void DrawExclusions(GlassPanel glass)
    {
        ImGui.Separator();
        float h = ImGui.GetTextLineHeight();
        float width = ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(ImGui.GetStyle().Colors[(int)ImGuiCol.CheckMark], "地圖黑名單");
        if (width > 17*h) ImGui.SameLine(width - 9*h);
        uint current = controller.CurrentTerritory;
        bool listed = settings.Excludes(current);
        ImGui.BeginDisabled(current == 0 || listed);
        bool add;
        if (glass.Gold)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, GlassPanel.Rgb(0x86630f));
            ImGui.PushStyleColor(ImGuiCol.Border, glass.Accent);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        }
        try { add = ImGui.Button(listed ? "當前地圖已加入" : "+ 新增當前地圖"); }
        finally
        {
            if (glass.Gold) { ImGui.PopStyleVar(); ImGui.PopStyleColor(2); }
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(current == 0 ? "等待角色載入" : TerritoryName(current));
        if (add) AddTerritory(current);
        ImGui.SetNextItemWidth(Math.Max(1,Math.Min(width*.55f,width-5*h)));
        ImGui.InputTextWithHint("##speedZone","地圖 ID",ref territoryInput,10);
        ImGui.SameLine();
        if (ImGui.Button("新增"))
        {
            uint.TryParse(territoryInput.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint id);
            AddTerritory(id);
        }
        ImGui.TextDisabled("黑名單內保留遊戲原速，臨時指令也不生效。");
        if (notice is not null) ImGui.TextWrapped(notice);
        if (settings.ExcludedTerritories.Count == 0) return;

        ImGui.TextDisabled("按住 Ctrl 點選移除");
        uint remove = 0;
        var height = ImGui.GetFrameHeightWithSpacing() * Math.Min(5, settings.ExcludedTerritories.Count) + 20;
        if (ImGui.BeginChild("##speedBlacklist", new System.Numerics.Vector2(0, height), true))
        {
            foreach (uint id in settings.ExcludedTerritories)
            {
                ImGui.PushID(unchecked((int)id));
                bool ctrl = ImGui.GetIO().KeyCtrl;
                float space = ImGui.GetContentRegionAvail().X;
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX()+Math.Max(1,space-4*h));
                ImGui.TextUnformatted((current == id ? "[當前] " : "") + TerritoryName(id));
                ImGui.PopTextWrapPos();
                if (space > 6*h) ImGui.SameLine(space-3*h);
                ImGui.BeginDisabled(!ctrl);
                if (ImGui.SmallButton("移除") && ctrl) remove = id;
                ImGui.EndDisabled();
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
        if (remove != 0 && settings.ExcludedTerritories.Remove(remove))
        {
            notice = null;
            controller.ExclusionsChanged();
        }
    }

    private static void Command(string command, string explanation)
    {
        ImGui.PushID(command);
        ImGui.TextUnformatted(command + " : " + explanation);
        ImGui.SameLine();
        if (ImGui.SmallButton("複製")) ImGui.SetClipboardText(command);
        ImGui.PopID();
    }
}
