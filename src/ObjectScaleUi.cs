using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class ObjectScaleUi(ObjectScaleSettings settings, ObjectScaleController controller, Action changed, string? drDirectory)
{
    private const string RulePopup = "規則設定###NexusScaleRule";
    private const string ImportPopup = "匯入 DR 大小規則###NexusScaleImport";
    private static readonly string[] MatchNames = ["名稱", "Data ID", "Object ID", "Model Chara ID", "Model Skeleton ID"];
    private static readonly string[] Modes = ["繪圖縮放 + 姓名板換算", "舊 DR 相容 (重建模型)"];
    private DrScaleImportResult? importPreview;
    private List<ObjectScaleRule>? undo;
    private ObjectScaleRule? editingRule;
    private bool replaceImport;
    private string? importMessage;
    private string search = "";
    internal bool Enabled => settings.Enabled;
    internal bool Blocked => controller.Blocked;

    private void Save() { settings.Normalize(); changed(); }

    internal void SetEnabled(bool value)
    {
        if (controller.Blocked && value) return;
        settings.Enabled = value; Save();
    }

    internal void Draw()
    {
        float scale = ImGui.GetIO().FontGlobalScale;
        if (controller.Status is { } status) ImGui.TextWrapped(status);
        int mode = settings.LegacyDrMode ? 1 : 0;
        ImGui.SetNextItemWidth(310 * scale);
        if (ImGui.Combo("縮放模式", ref mode, Modes, Modes.Length))
        { settings.LegacyDrMode = mode == 1; Save(); }
        ImGui.TextDisabled(settings.LegacyDrMode
            ? "縮放後重建模型, 由遊戲重新計算姓名板位置."
            : "姓名板高度由 Nexus 依原生位置及縮放倍率換算.");
        ImGui.TextUnformatted($"規則 {settings.Rules.Count} 筆 / 已勾選 {settings.Rules.Count(r => r.Enabled)} 筆 / 套用中 {controller.ActiveCount} 個對象");
        ImGui.Separator();

        var target = controller.Target();
        bool openRule = false, openImport = false;
        ImGui.BeginDisabled(target is null || settings.Rules.Count >= 256);
        if (ImGui.Button("+ 從當前目標新增"))
        {
            var t = target!.Subject;
            editingRule = new ObjectScaleRule
            {
                Note = t.Name,
                Match = t.DataId != 0 ? ObjectScaleMatch.DataId : ObjectScaleMatch.Name,
                Value = t.DataId != 0 ? t.DataId.ToString(CultureInfo.InvariantCulture) : t.Name
            };
            settings.Rules.Add(editingRule); Save(); openRule = true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(settings.Rules.Count >= 256);
        if (ImGui.Button("+ 新增空白規則"))
        {
            editingRule = new ObjectScaleRule { Match = ObjectScaleMatch.Name };
            settings.Rules.Add(editingRule); Save(); openRule = true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("匯入 DR 規則")) openImport = true;
        if (target is null) ImGui.TextDisabled("尚未選取目標.");
        else
        {
            var t = target.Subject;
            ImGui.TextUnformatted($"當前目標: {t.Name}");
            ImGui.TextUnformatted($"Data ID: {t.DataId} / Object ID: {t.ObjectId}");
            ImGui.TextUnformatted($"Model Chara ID: {t.ModelCharaId} / Model Skeleton ID: {t.ModelSkeletonId}");
        }

        ImGui.SetNextItemWidth(260 * scale);
        ImGui.InputTextWithHint("##scale-search", "搜尋備註, 類型或 ID", ref search, 128);
        ImGui.SameLine();
        if (ImGui.SmallButton("清除搜尋")) search = "";
        ImGui.Spacing();
        openRule |= DrawRules(scale);
        ImGui.TextDisabled("拖曳倍率可調整大小, Ctrl + 點擊倍率可直接輸入. 1.00x 為原尺寸.");
        ImGui.TextDisabled("規則由上而下生效. 刪除時請按住 Ctrl 再點選刪除.");
        if (openRule) ImGui.OpenPopup(RulePopup);
        if (openImport) ImGui.OpenPopup(ImportPopup);
        DrawRuleDialog();
        DrawImportDialog();
    }

    private bool DrawRules(float scale)
    {
        int moveFrom = -1, moveTo = -1, delete = -1;
        bool openRule = false;
        float height = Math.Clamp((settings.Rules.Count + 1) * (ImGui.GetFrameHeightWithSpacing() + 4 * scale),
            150 * scale, 430 * scale);
        float width = Math.Max(900 * scale, ImGui.GetContentRegionAvail().X - 2 * scale);
        var flags = ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp;
        if (!ImGui.BeginTable("ObjectScaleRulesV2", 7, flags, new Vector2(0, height), width)) return false;
        try
        {
            ImGui.TableSetupColumn("啟用", ImGuiTableColumnFlags.WidthFixed, 42 * scale);
            ImGui.TableSetupColumn("備註", ImGuiTableColumnFlags.WidthStretch, 2);
            ImGui.TableSetupColumn("比對方式", ImGuiTableColumnFlags.WidthFixed, 145 * scale);
            ImGui.TableSetupColumn("比對值", ImGuiTableColumnFlags.WidthStretch, 1.2f);
            ImGui.TableSetupColumn("縮放", ImGuiTableColumnFlags.WidthFixed, 100 * scale);
            ImGui.TableSetupColumn("特效", ImGuiTableColumnFlags.WidthFixed, 42 * scale);
            ImGui.TableSetupColumn("操作", ImGuiTableColumnFlags.WidthFixed, 180 * scale);
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();
            int visible = 0;
            for (int i = 0; i < settings.Rules.Count; i++)
            {
                var r = settings.Rules[i];
                if (search.Length != 0 && !r.Note.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !r.Value.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !MatchNames[(int)r.Match].Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                visible++;
                ImGui.PushID(i);
                try
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetColumnIndex(0);
                    bool enabled = r.Enabled;
                    if (ImGui.Checkbox("##enabled", ref enabled)) { r.Enabled = enabled; Save(); }
                    ImGui.TableSetColumnIndex(1);
                    string note = r.Note;
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.InputText("##note", ref note, 128)) { r.Note = note; Save(); }
                    ImGui.TableSetColumnIndex(2);
                    int kind = (int)r.Match;
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.Combo("##kind", ref kind, MatchNames, MatchNames.Length))
                    { r.Match = (ObjectScaleMatch)kind; Save(); }
                    ImGui.TableSetColumnIndex(3);
                    string value = r.Value;
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.InputText("##value", ref value, 128)) { r.Value = value; Save(); }
                    if (r.Enabled && CompiledScaleRule.Compile(r) is null && ImGui.IsItemHovered())
                        ImGui.SetTooltip("請填入有效名稱或 ID. ID 可用十進位或 0x 十六進位.");
                    ImGui.TableSetColumnIndex(4);
                    float factor = r.Scale;
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.DragFloat("##scale", ref factor, .01f, .05f, 5, "%.2fx", ImGuiSliderFlags.AlwaysClamp))
                    { r.Scale = factor; Save(); }
                    ImGui.TableSetColumnIndex(5);
                    bool vfx = r.ScaleVfx;
                    if (ImGui.Checkbox("##vfx", ref vfx)) { r.ScaleVfx = vfx; Save(); }
                    ImGui.TableSetColumnIndex(6);
                    ImGui.BeginDisabled(i == 0);
                    if (ImGui.SmallButton("^")) { moveFrom = i; moveTo = i - 1; }
                    ImGui.EndDisabled();
                    ImGui.SameLine(0, 4 * scale);
                    ImGui.BeginDisabled(i + 1 == settings.Rules.Count);
                    if (ImGui.SmallButton("v")) { moveFrom = i; moveTo = i + 1; }
                    ImGui.EndDisabled();
                    ImGui.SameLine(0, 4 * scale);
                    if (ImGui.SmallButton("設定")) { editingRule = r; openRule = true; }
                    ImGui.SameLine(0, 4 * scale);
                    bool armed = ImGui.GetIO().KeyCtrl;
                    ImGui.BeginDisabled(!armed);
                    if (ImGui.SmallButton("刪除") && armed) delete = i;
                    ImGui.EndDisabled();
                    if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                        ImGui.SetTooltip("按住 Ctrl 再點選, 才會刪除此規則.");
                }
                finally { ImGui.PopID(); }
            }
            if (visible == 0)
            {
                ImGui.TableNextRow(); ImGui.TableSetColumnIndex(1);
                ImGui.TextDisabled(settings.Rules.Count == 0 ? "尚未新增規則." : "沒有符合搜尋的規則.");
            }
        }
        finally { ImGui.EndTable(); }
        // Structural edits happen after rendering so row IDs cannot change mid-frame.
        if (delete >= 0)
        {
            if (ReferenceEquals(editingRule, settings.Rules[delete])) editingRule = null;
            settings.Rules.RemoveAt(delete); Save();
        }
        else if (moveFrom >= 0 && moveTo >= 0 && moveTo < settings.Rules.Count)
        {
            (settings.Rules[moveFrom], settings.Rules[moveTo]) = (settings.Rules[moveTo], settings.Rules[moveFrom]);
            Save();
        }
        return openRule;
    }

    private void DrawRuleDialog()
    {
        bool open = editingRule is not null;
        ImGui.SetNextWindowSize(new Vector2(500 * ImGui.GetIO().FontGlobalScale, 0), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal(RulePopup, ref open, ImGuiWindowFlags.AlwaysAutoResize))
        { if (!open) editingRule = null; return; }
        try
        {
            if (editingRule is not { } r || !settings.Rules.Contains(r)) { ImGui.CloseCurrentPopup(); return; }
            bool enabled = r.Enabled;
            if (ImGui.Checkbox("啟用此規則", ref enabled)) { r.Enabled = enabled; Save(); }
            string note = r.Note, value = r.Value;
            int kind = (int)r.Match;
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("備註", ref note, 128)) { r.Note = note; Save(); }
            ImGui.SetNextItemWidth(260);
            if (ImGui.Combo("比對方式", ref kind, MatchNames, MatchNames.Length)) { r.Match = (ObjectScaleMatch)kind; Save(); }
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputText("比對值", ref value, 128)) { r.Value = value; Save(); }
            float factor = r.Scale;
            ImGui.SetNextItemWidth(200);
            if (ImGui.DragFloat("模型縮放", ref factor, .01f, .05f, 5, "%.2fx", ImGuiSliderFlags.AlwaysClamp))
            { r.Scale = factor; Save(); }
            bool vfx = r.ScaleVfx;
            if (ImGui.Checkbox("同時縮放特效", ref vfx)) { r.ScaleVfx = vfx; Save(); }
            ImGui.Separator();
            ImGui.TextUnformatted("姓名 / 血條");
            ImGui.BeginDisabled(settings.LegacyDrMode);
            bool follow = r.FollowNameplate;
            if (ImGui.Checkbox("高度跟隨縮放倍率", ref follow)) { r.FollowNameplate = follow; Save(); }
            float offset = r.NameplateOffsetY;
            ImGui.SetNextItemWidth(200);
            if (ImGui.DragFloat("高度微調", ref offset, .05f, -20, 20, "%.2f", ImGuiSliderFlags.AlwaysClamp))
            { r.NameplateOffsetY = offset; Save(); }
            ImGui.EndDisabled();
            ImGui.TextWrapped(settings.LegacyDrMode
                ? "舊 DR 相容模式由遊戲定位姓名板, 不使用這兩個設定."
                : "Nexus 依原生位置等比換算高度. 微調正值往上, 負值往下.");
            if (r.Enabled && CompiledScaleRule.Compile(r) is null)
                ImGui.TextWrapped("比對值尚未填妥, 此規則暫不生效.");
            ImGui.Separator();
            if (ImGui.Button("完成")) { editingRule = null; ImGui.CloseCurrentPopup(); }
        }
        finally { ImGui.EndPopup(); }
        if (!open) editingRule = null;
    }

    private void DrawImportDialog()
    {
        bool open = true;
        ImGui.SetNextWindowSize(new Vector2(690, 460) * ImGui.GetIO().FontGlobalScale, ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(460, 300), new Vector2(1400, 1000));
        if (!ImGui.BeginPopupModal(ImportPopup, ref open, ImGuiWindowFlags.None)) return;
        try
        {
            ImGui.TextWrapped("讀取 DR 設定或匯出文字, 先預覽再匯入. 只帶入大小規則, 不帶入半徑.");
            if (ImGui.Button("讀取 DR 設定"))
            { importPreview = DrScaleImport.ReadFromDirectory(drDirectory); importMessage = importPreview.Message; }
            ImGui.SameLine();
            if (ImGui.Button("讀取剪貼簿"))
            { importPreview = DrScaleImport.Parse(ImGui.GetClipboardText()); importMessage = importPreview.Message; }
            if (!string.IsNullOrEmpty(importMessage ?? settings.DrImportMessage))
                ImGui.TextWrapped(importMessage ?? settings.DrImportMessage);
            if (importPreview is { CanImport: true } preview)
            {
                ImGui.TextUnformatted($"預覽 {preview.Rules.Count} 筆 / 略過 {preview.Skipped} 筆");
                if (ImGui.BeginTable("DRScalePreviewV2", 5,
                    ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY,
                    new Vector2(0, 180 * ImGui.GetIO().FontGlobalScale)))
                {
                    try
                    {
                        ImGui.TableSetupColumn("啟用"); ImGui.TableSetupColumn("備註");
                        ImGui.TableSetupColumn("比對方式"); ImGui.TableSetupColumn("比對值"); ImGui.TableSetupColumn("縮放");
                        ImGui.TableSetupScrollFreeze(0, 1); ImGui.TableHeadersRow();
                        foreach (var r in preview.Rules)
                        {
                            ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0); ImGui.TextUnformatted(r.Enabled ? "ON" : "OFF");
                            ImGui.TableSetColumnIndex(1); ImGui.TextUnformatted(r.Note);
                            ImGui.TableSetColumnIndex(2); ImGui.TextUnformatted(MatchNames[(int)r.Match]);
                            ImGui.TableSetColumnIndex(3); ImGui.TextUnformatted(r.Value);
                            ImGui.TableSetColumnIndex(4); ImGui.TextUnformatted(r.Scale.ToString("0.00", CultureInfo.InvariantCulture) + "x");
                        }
                    }
                    finally { ImGui.EndTable(); }
                }
                ImGui.Checkbox("取代目前全部大小規則", ref replaceImport);
                ImGui.TextDisabled("未勾選時合併匯入, 保留目前同類規則.");
                if (ImGui.Button("套用預覽"))
                {
                    undo = settings.Rules.Select(DrScaleImport.Copy).ToList();
                    settings.Rules = DrScaleImport.Merge(settings.Rules, preview.Rules, replaceImport);
                    settings.DrImportComplete = true;
                    importMessage = $"已匯入, 目前共 {settings.Rules.Count} 筆規則. 功能開關與縮放模式維持原狀.";
                    settings.DrImportMessage = importMessage; importPreview = null;
                    Save(); ImGui.CloseCurrentPopup();
                }
            }
            ImGui.BeginDisabled(undo is null);
            if (ImGui.Button("復原上次手動匯入"))
            {
                settings.Rules = undo!.Select(DrScaleImport.Copy).ToList();
                undo = null; importPreview = null;
                settings.DrImportMessage = importMessage = "已復原上次手動匯入前的規則.";
                Save();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGui.Button("關閉")) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }
}
