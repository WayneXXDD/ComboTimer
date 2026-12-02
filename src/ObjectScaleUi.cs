using System.Globalization;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class ObjectScaleUi(ObjectScaleSettings settings, ObjectScaleController controller, Action changed, string? drDirectory)
{
    private static readonly string[] MatchNames = ["名稱", "Data ID（同種對象）", "Object ID（目前實例）", "Model Chara ID", "Model Skeleton ID"];
    private DrScaleImportResult? importPreview;
    private List<ObjectScaleRule>? undo;
    private bool replaceImport;
    private string? importMessage;
    internal bool Enabled => settings.Enabled;
    internal bool Blocked => controller.Blocked;

    private void Save()
    {
        settings.Normalize(); changed();
    }

    internal void SetEnabled(bool value)
    {
        if (controller.Blocked && value) return;
        settings.Enabled = value; Save();
    }

    internal void Draw()
    {
        ImGui.TextWrapped("依規則縮放角色／怪物模型，並讓頭頂姓名與血條跟著調整。規則由上而下，以第一個符合的規則為準。");
        if (controller.Status is { } status) ImGui.TextWrapped(status);
        ImGui.TextUnformatted($"目前套用：{controller.ActiveCount} 個對象");
        bool legacy = settings.LegacyDrMode;
        if (ImGui.Checkbox("舊 DR 相容模式（重建模型）", ref legacy))
        { settings.LegacyDrMode = legacy; Save(); }
        ImGui.TextWrapped(legacy
            ? "以物件縮放＋原生模型重建處理，姓名／血條位置由遊戲重新計算。保留原判定半徑；目前遊戲版本的同步效果仍需實測。"
            : "使用繪圖縮放，並獨立同步頭頂姓名／血條高度。可切換舊 DR 相容模式進行比較。");
        DrawImport();
        ImGui.Spacing();
        var target = controller.Target();
        if (target is not null)
        {
            var t = target.Subject;
            ImGui.TextWrapped($"目前目標：{t.Name}   Data ID：{t.DataId}");
            ImGui.TextWrapped($"Object ID：{t.ObjectId}   Model：{t.ModelCharaId} / {t.ModelSkeletonId}");
        }
        else ImGui.TextDisabled("先選取要縮放的角色或怪物。");
        ImGui.BeginDisabled(target is null || settings.Rules.Count >= 256);
        if (ImGui.Button("從目前目標新增規則"))
        {
            var t = target!.Subject;
            settings.Rules.Add(new ObjectScaleRule
            {
                Note = t.Name,
                Match = t.DataId != 0 ? ObjectScaleMatch.DataId : ObjectScaleMatch.Name,
                Value = t.DataId != 0 ? t.DataId.ToString(CultureInfo.InvariantCulture) : t.Name
            });
            Save();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(settings.Rules.Count >= 256);
        if (ImGui.Button("新增空白規則"))
        {
            settings.Rules.Add(new ObjectScaleRule { Match = ObjectScaleMatch.Name });
            Save();
        }
        ImGui.EndDisabled();
        ImGui.TextWrapped("比例 1 為原尺寸，0.5 為一半。血條高度微調只用於繪圖縮放模式，正值往上、負值往下。這不會移動 HUD 的目標血條或敵人清單。");
        ImGui.Separator();

        for (int i = 0; i < settings.Rules.Count; i++)
        {
            var r = settings.Rules[i];
            ImGui.PushID(i);
            bool enabled = r.Enabled;
            if (ImGui.Checkbox("啟用", ref enabled)) { r.Enabled = enabled; Save(); }
            ImGui.SameLine();
            ImGui.TextUnformatted($"規則 {i + 1}");
            ImGui.SameLine();
            if (ImGui.SmallButton("上移") && i > 0)
            { (settings.Rules[i - 1], settings.Rules[i]) = (settings.Rules[i], settings.Rules[i - 1]); Save(); }
            ImGui.SameLine();
            if (ImGui.SmallButton("下移") && i + 1 < settings.Rules.Count)
            { (settings.Rules[i + 1], settings.Rules[i]) = (settings.Rules[i], settings.Rules[i + 1]); Save(); }
            ImGui.SameLine();
            if (ImGui.SmallButton("刪除"))
            { settings.Rules.RemoveAt(i); Save(); ImGui.PopID(); i--; continue; }
            string note = r.Note;
            ImGui.SetNextItemWidth(270);
            if (ImGui.InputText("備註", ref note, 128)) { r.Note = note; Save(); }
            int kind = (int)r.Match;
            ImGui.SetNextItemWidth(220);
            if (ImGui.Combo("比對方式", ref kind, MatchNames, MatchNames.Length))
            { r.Match = (ObjectScaleMatch)kind; Save(); }
            string value = r.Value;
            ImGui.SetNextItemWidth(270);
            if (ImGui.InputText("比對值", ref value, 128)) { r.Value = value; Save(); }
            float scale = r.Scale;
            ImGui.SetNextItemWidth(200);
            if (ImGui.DragFloat("模型縮放", ref scale, .01f, .05f, 5, "%.2f"))
            { r.Scale = scale; Save(); }
            ImGui.BeginDisabled(settings.LegacyDrMode);
            bool follow = r.FollowNameplate;
            if (ImGui.Checkbox("頭頂姓名／血條跟隨縮放", ref follow)) { r.FollowNameplate = follow; Save(); }
            float offset = r.NameplateOffsetY;
            ImGui.SetNextItemWidth(200);
            if (ImGui.DragFloat("血條高度微調", ref offset, .05f, -20, 20, "%.2f"))
            { r.NameplateOffsetY = offset; Save(); }
            ImGui.EndDisabled();
            bool vfx = r.ScaleVfx;
            if (ImGui.Checkbox("同時縮放特效", ref vfx)) { r.ScaleVfx = vfx; Save(); }
            if (CompiledScaleRule.Compile(r) is null && r.Enabled)
                ImGui.TextWrapped("這條規則的比對值尚未填妥，暫不生效。ID 可用十進位或 0x 開頭的十六進位。");
            ImGui.Separator();
            ImGui.PopID();
        }
    }
    private void DrawImport()
    {
        ImGui.Separator();
        ImGui.TextUnformatted("DR 大小規則匯入");
        ImGui.TextWrapped(importMessage ?? settings.DrImportMessage);
        if (ImGui.Button("讀取 DR 設定預覽"))
        { importPreview = DrScaleImport.ReadFromDirectory(drDirectory); importMessage = importPreview.Message; }
        ImGui.SameLine();
        if (ImGui.Button("讀取剪貼簿匯出預覽"))
        { importPreview = DrScaleImport.Parse(ImGui.GetClipboardText()); importMessage = importPreview.Message; }
        if (importPreview is { CanImport: true } preview)
        {
            ImGui.Checkbox("取代目前大小規則（未勾選時保留目前同類規則）", ref replaceImport);
            if (ImGui.Button("套用這次預覽"))
            {
                undo = settings.Rules.Select(DrScaleImport.Copy).ToList();
                settings.Rules = DrScaleImport.Merge(settings.Rules, preview.Rules, replaceImport);
                settings.DrImportComplete = true;
                importMessage = $"已套用，現在共 {settings.Rules.Count} 筆規則。功能與相容模式的開關維持原狀。";
                settings.DrImportMessage = importMessage;
                importPreview = null;
                Save();
            }
            ImGui.TextUnformatted($"預覽：{preview.Rules.Count} 筆；略過 {preview.Skipped} 筆。");
            if (ImGui.BeginChild("DR import preview", new System.Numerics.Vector2(0, 120), true))
                foreach (var r in preview.Rules)
                    ImGui.TextUnformatted($"{(r.Enabled ? "ON" : "OFF")}  {r.Note}  {MatchNames[(int)r.Match]}={r.Value}  ×{r.Scale.ToString("0.##", CultureInfo.InvariantCulture)}");
            ImGui.EndChild();
        }
        ImGui.BeginDisabled(undo is null);
        if (ImGui.Button("復原上次手動匯入"))
        {
            settings.Rules = undo!.Select(DrScaleImport.Copy).ToList();
            undo = null; importMessage = "已復原上次手動匯入前的大小規則；其他設定保持不變。";
            settings.DrImportMessage = importMessage;
            Save();
        }
        ImGui.EndDisabled();
        ImGui.TextWrapped("首次載入只在大小規則為空時嘗試匯入。手動匯入先預覽；不讀取或修改 DR 的其他功能設定，不匯入半徑。");
        ImGui.Separator();
    }

}
