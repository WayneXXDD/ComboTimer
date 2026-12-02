using System.Globalization;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class ObjectScaleUi(ObjectScaleSettings settings, ObjectScaleController controller, Action changed)
{
    private static readonly string[] MatchNames = ["名稱", "Data ID（同種對象）", "Object ID（目前實例）", "Model Chara ID", "Model Skeleton ID"];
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
        ImGui.TextWrapped("比例 1 為原尺寸，0.5 為一半。血條高度微調以遊戲世界座標為單位，正值往上、負值往下。這不會移動 HUD 的目標血條或敵人清單。");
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
            bool follow = r.FollowNameplate;
            if (ImGui.Checkbox("頭頂姓名／血條跟隨縮放", ref follow)) { r.FollowNameplate = follow; Save(); }
            float offset = r.NameplateOffsetY;
            ImGui.SetNextItemWidth(200);
            if (ImGui.DragFloat("血條高度微調", ref offset, .05f, -20, 20, "%.2f"))
            { r.NameplateOffsetY = offset; Save(); }
            bool vfx = r.ScaleVfx;
            if (ImGui.Checkbox("同時縮放特效", ref vfx)) { r.ScaleVfx = vfx; Save(); }
            if (CompiledScaleRule.Compile(r) is null && r.Enabled)
                ImGui.TextWrapped("這條規則的比對值尚未填妥，暫不生效。ID 可用十進位或 0x 開頭的十六進位。");
            ImGui.Separator();
            ImGui.PopID();
        }
    }
}
