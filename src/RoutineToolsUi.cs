using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed class RoutineToolsUi(RoutineToolsSettings settings, RoutineToolsController controller,
    IDataManager data, System.Action changed)
{
    private List<(uint Id, string Name)>? territories;
    private string filter = "";
    internal bool Enabled(int feature) => controller.Enabled(feature);
    internal string? BlockReason(int feature) => controller.BlockReason(feature);
    internal void SetEnabled(int feature, bool value) => controller.SetEnabled(feature, value);
    internal void Draw(int feature)
    {
        ImGui.TextWrapped(controller.Status(feature));
        ImGui.Separator();
        switch (feature)
        {
            case 0: Repair(); break;
            case 1:
                Check("按住 Ctrl 暫停跳對話", settings.Talk.PauseWithControl, v => settings.Talk.PauseWithControl = v);
                ImGui.TextWrapped("沿用 DR / FDR 的完整跳對話流程：對話回呼、短對話、字幕排程與 Talk / TalkSubtitle 視窗。");
                ImGui.TextWrapped("直接完成原版對話等待，不使用模擬點擊或較窄的定時推進方式。");
                break;
            case 2: Cutscene(); break;
            case 3:
                int count = settings.PartyFinder.PageSize;
                if (ImGui.InputInt("每頁招募數量", ref count, 1, 10))
                { settings.PartyFinder.PageSize = Math.Clamp(count, 1, 100); changed(); }
                ImGui.TextWrapped("支援 1 至 100。開啟招募板後重新整理一次，修改數量後也請重新整理。");
                ImGui.TextWrapped("沿用原版招募顯示函式及數量欄位。掛鉤無法辨識時會停用此功能並顯示原因。");
                ImGui.TextWrapped("停用時會還原仍由 Nexus 控制的單頁數量；重新整理或重開招募板可更新顯示。");
                if (!string.IsNullOrEmpty(settings.PartyFinder.ImportMessage)) ImGui.TextWrapped(settings.PartyFinder.ImportMessage);
                break;
            case 4:
                ImGui.TextWrapped("沿用原版的五個攔截點，處理黑色遮罩、白色淡入淡出與事件淡入淡出。");
                ImGui.TextWrapped("載入、事件流程與操作限制繼續由遊戲處理，這項功能不會加快實際載入。");
                ImGui.TextWrapped("包含角色載入前的原版處理範圍。停用或卸載會解除此模組的全部攔截。");
                break;
        }
        ImGui.Spacing(); ImGui.Separator();
        ImGui.TextWrapped("請先關閉 DR / FDR 的同名模組，再啟用 Nexus 的對應功能。");
        if (controller.Faulted(feature) && controller.BlockReason(feature) is null &&
            ImGui.Button("重試並啟用")) controller.SetEnabled(feature, true);
    }
    private void Repair()
    {
        float threshold = settings.Repair.RepairThreshold;
        if (ImGui.InputFloat("耐久度門檻 (%)", ref threshold, 1, 10, "%.1f") && float.IsFinite(threshold))
        { settings.Repair.RepairThreshold = Math.Clamp(threshold, 0, 100); changed(); }
        Check("允許附近 NPC 修理", settings.Repair.AllowNPCRepair, v => settings.Repair.AllowNPCRepair = v);
        if (settings.Repair.AllowNPCRepair)
            Check("優先 NPC 修理", settings.Repair.PrioritizeNPCRepair, v => settings.Repair.PrioritizeNPCRepair = v);
        ImGui.BeginDisabled(!settings.Repair.Enabled || controller.BlockReason(0) is not null);
        if (ImGui.Button("立即檢查裝備")) controller.RequestRepair();
        ImGui.EndDisabled();
        ImGui.TextWrapped("保留原版的耐久度門檻、自行修理、NPC 優先與不足時交由 NPC 修理的流程。");
        ImGui.TextWrapped("檢查製作職業等級與暗物質。材料足夠時整套修理；不足時逐件修理可處理的裝備，間隔 3 秒。");
        ImGui.TextWrapped("NPC 可用性依原版的修理事件判斷，不額外限制 6 碼；使用相同事件服務請求與修理指令，會消耗金幣。");
        ImGui.TextWrapped("切區、停用或卸載時取消工作並關閉本模組開啟的修理視窗。PvP 對戰內不執行修理。");
        if (!string.IsNullOrEmpty(settings.Repair.ImportMessage)) ImGui.TextWrapped(settings.Repair.ImportMessage);
    }
    private void Cutscene()
    {
        Check("按住 Ctrl 暫停跳過場", settings.Cutscene.PauseWithControl, v => settings.Cutscene.PauseWithControl = v);
        bool whitelist = settings.Cutscene.WorkMode;
        if (ImGui.Checkbox("只在勾選的區域生效", ref whitelist))
        { settings.Cutscene.WorkMode = whitelist; changed(); }
        ImGui.TextWrapped(whitelist ? "目前為允許名單；未勾選的區域不會跳過。" : "目前為排除名單；勾選的區域不會跳過，其他區域會跳過。");
        var selected = whitelist ? settings.Cutscene.WhitelistZones : settings.Cutscene.BlacklistZones;
        uint current = controller.CurrentTerritory;
        ImGui.BeginDisabled(current == 0);
        if (ImGui.Button(selected.Contains(current) ? "移除當前區域" : "加入當前區域"))
        { if (!selected.Add(current)) selected.Remove(current); changed(); }
        ImGui.EndDisabled();
        ImGui.SameLine(); ImGui.TextUnformatted("當前區域 ID: " + current);
        ImGui.InputText("搜尋區域名稱或 ID", ref filter, 128);
        territories ??= data.GetExcelSheet<TerritoryType>()?
            .Where(t => t.RowId != 0).Select(t => (t.RowId, t.PlaceName.Value.Name.ToString()))
            .Select(t => (t.RowId, string.IsNullOrWhiteSpace(t.Item2) ? "Territory " + t.RowId : t.Item2))
            .OrderBy(t => t.Item2, StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        if (ImGui.BeginChild("cutscene-zones", new System.Numerics.Vector2(0, 220), true))
        {
            foreach (var (id, name) in territories.Where(t => filter.Length == 0
                ? selected.Contains(t.Id) : t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    t.Id.ToString().Contains(filter, StringComparison.Ordinal)).Take(200))
            {
                bool value = selected.Contains(id);
                if (ImGui.Checkbox(name + " (" + id + ")###zone-" + id, ref value))
                { if (value) selected.Add(id); else selected.Remove(id); changed(); }
            }
        }
        ImGui.EndChild();
        ImGui.TextWrapped("未輸入搜尋時顯示已選區域。保留 DR 的允許／排除名單語意與設定。");
        ImGui.TextWrapped("包含原版的不可跳過分支調整、未看過判斷、事件與 Lua 播放攔截、片尾、To Be Continued 及 PointMenu 自動推進。");
        ImGui.TextWrapped("區域名單和可選 Ctrl 暫停控制自動跳過流程。與原版相同，不可跳過分支調整在本模組啟用期間維持套用，停用後復原。");
        if (!string.IsNullOrEmpty(settings.Cutscene.ImportMessage)) ImGui.TextWrapped(settings.Cutscene.ImportMessage);
    }
    private void Check(string label, bool value, Action<bool> apply)
    { if (ImGui.Checkbox(label, ref value)) { apply(value); changed(); } }
}
