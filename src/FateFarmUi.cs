using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace WayneComboTimer;

internal sealed class FateFarmUi(FateFarmSettings config, FateFarmController controller,
    IDalamudPluginInterface pi, Action changed, Action<Action> onFramework)
{
    private static readonly string[] Modes = ["單一地圖", "主地圖／副地圖", "多地圖輪替", "自訂目標"];
    private static readonly string[] Providers = ["Rotation Solver Reborn", "Wrath Combo", "自訂指令", "BossMod Reborn"];
    private uint goalTerritory;
    private uint goalItem;
    private uint goalQuantity = 1;
    private uint goalRuns;
    private uint excludedFate;
    private long nextDependencyPoll;
    private bool hasNavmesh, hasBmr, hasRsr, hasWrath;

    internal bool Enabled => config.Enabled;

    internal void SetEnabled(bool value)
    {
        config.Enabled = value;
        changed();
        if (!value) onFramework(() => controller.Stop("功能已停用"));
    }

    internal void DrawDependencies()
    {
        ReadDependencyStatus();
        Dependency("vnavmesh", hasNavmesh, "必需。用原版插件計算路線和移動。");
        Dependency("BossMod Reborn", hasBmr, "DR 的前置插件。Nexus 選用 BMR 出招時，需要 BMR 和目前職業的出招預設。");
        Dependency("Rotation Solver Reborn", hasRsr, "選用 RSR 出招時必需。");
        Dependency("Wrath Combo", hasWrath, "選用 Wrath 出招時必需。");
        ImGui.Separator();
        ImGui.TextWrapped("Nexus 已內建 FATE 等級同步和開始 NPC 互動。交付請勾選 Fate 裡的 Auto Item Submit。自動修理和跳對話可沿用 Automation 裡的開關。");
    }

    private void ReadDependencyStatus()
    {
        long now = Environment.TickCount64;
        if (now < nextDependencyPoll) return;
        nextDependencyPoll = now + 1000;
        hasNavmesh = controller.HasPlugin("vnavmesh");
        hasBmr = controller.HasPlugin("BossModReborn");
        hasRsr = controller.HasPlugin("RotationSolver");
        hasWrath = controller.HasPlugin("WrathCombo");
    }

    private void Dependency(string name, bool enabled, string details)
    {
        ImGui.TextUnformatted(name + (enabled ? "  [已載入]" : "  [未載入]"));
        ImGui.SameLine();
        if (ImGui.SmallButton("插件清單##" + name)) pi.OpenPluginInstallerTo(searchText: name);
        ImGui.TextWrapped(details);
        ImGui.Spacing();
    }

    internal void Draw()
    {
        ImGui.TextUnformatted(controller.Status);
        if (controller.CurrentFateName.Length != 0) ImGui.TextUnformatted(controller.CurrentFateName);
        if (!config.Enabled)
        {
            ImGui.TextDisabled("啟用左側 Auto FATE 後，即可設定並手動開始。");
            return;
        }

        if (controller.Running)
        {
            if (ImGui.Button("停止")) onFramework(() => controller.Stop("已手動停止"));
        }
        else if (ImGui.Button("開始")) onFramework(controller.Start);
        ImGui.SameLine();
        ImGui.TextDisabled("/ctfate start | stop | toggle | status");
        ImGui.Separator();

        ImGui.BeginDisabled(controller.Running);
        try
        {
            int mode = (int)config.Mode;
            if (ImGui.Combo("模式", ref mode, Modes, Modes.Length)) { config.Mode = (FateFarmMode)mode; changed(); }
            if (ImGui.SmallButton("讀取已解鎖區域")) onFramework(controller.RefreshUnlocked);
            if (config.Mode == FateFarmMode.SingleZone)
                ZoneCombo("地圖", config.SingleZone, id => config.SingleZone = id);
            else if (config.Mode == FateFarmMode.MainSubZone)
            {
                ZoneCombo("主地圖", config.MainZone, id => config.MainZone = id);
                ZoneCombo("副地圖", config.SubZone, id => config.SubZone = id, allowCurrent: false);
            }
            else if (config.Mode == FateFarmMode.MultiZone)
                DrawMultiZone();
            else DrawGoals();

            ImGui.Separator();
            int provider = (int)config.CombatProvider;
            if (ImGui.Combo("出招插件", ref provider, Providers, Providers.Length))
            { config.CombatProvider = (FateCombatProvider)provider; changed(); }

            if (config.CombatProvider == FateCombatProvider.Custom)
            {
                string start = config.AttackStart, stop = config.AttackStop;
                if (ImGui.InputText("開始攻擊指令", ref start, 240)) { config.AttackStart = start; changed(); }
                if (ImGui.InputText("停止攻擊指令", ref stop, 240)) { config.AttackStop = stop; changed(); }
            }
            else if (config.CombatProvider == FateCombatProvider.BossMod)
            {
                string preset = config.BossModPreset;
                if (ImGui.InputText("BMR 出招預設名稱", ref preset, 120))
                { config.BossModPreset = preset; changed(); }
                ImGui.TextWrapped("選用已在 BMR 建立的出招預設。Nexus 會在戰鬥結束後還原原本使用的預設。");
            }
            else
            {
                var pair = config.Commands();
                ImGui.TextDisabled(pair.Start + "   /   " + pair.Stop);
            }

            float range = config.AttackRange;
            if (ImGui.SliderFloat("接戰距離 (y)", ref range, 2f, 25f, "%.1f"))
            { config.AttackRange = range; changed(); }

            DrawOptions();
        }
        finally { ImGui.EndDisabled(); }
    }

    private void DrawMultiZone()
    {
        if (!ImGui.BeginCombo("輪替地圖", $"{config.Zones.Count} 個區域")) return;
        try
        {
            foreach (uint id in controller.UnlockedZones.Concat(config.Zones).Distinct())
                if (ImGui.Selectable(controller.ZoneName(id) + "##" + id, config.Zones.Contains(id),
                    ImGuiSelectableFlags.DontClosePopups))
                {
                    if (!config.Zones.Remove(id)) config.Zones.Add(id);
                    changed();
                }
        }
        finally { ImGui.EndCombo(); }
        if (config.Zones.Count != 0) ImGui.TextWrapped(string.Join("、", config.Zones.Select(controller.ZoneName)));
    }

    private void DrawGoals()
    {
        string[] names = ["自行設定", .. FateGoals.Presets.Select(p => p.Name)];
        int selected = config.Preset;
        if (ImGui.Combo("目標預設", ref selected, names, names.Length)) { config.Preset = selected; changed(); }
        if (config.Preset == 0)
        {
            ZoneCombo("目標地圖", goalTerritory, id => goalTerritory = id);
            ReadId("物品 ID", ref goalItem);
            ReadId("物品數量", ref goalQuantity);
            ReadId("至少完成場數", ref goalRuns);
            if (ImGui.SmallButton("新增目標"))
            {
                var goal = new FateZoneGoal(goalTerritory == 0 ? controller.CurrentZone : goalTerritory,
                    goalQuantity == 0 ? 0 : goalItem, goalQuantity, goalRuns);
                if (goal.IsValid && !config.Goals.Contains(goal)) { config.Goals.Add(goal); changed(); }
            }
        }

        IReadOnlyList<FateZoneGoal> goals = config.Preset == 0 ? config.Goals : FateGoals.Presets[config.Preset - 1].Goals;
        if (!ImGui.BeginTable("goals", 4, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg)) return;
        int remove = -1;
        try
        {
            ImGui.TableSetupColumn("地圖");
            ImGui.TableSetupColumn("目標");
            ImGui.TableSetupColumn("進度");
            ImGui.TableSetupColumn("操作");
            ImGui.TableHeadersRow();
            for (int i = 0; i < goals.Count; i++)
            {
                var goal = goals[i];
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted(controller.ZoneName(goal.Territory));
                ImGui.TableSetColumnIndex(1);
                string item = goal.ItemId == 0 ? "" : controller.ItemName(goal.ItemId);
                ImGui.TextUnformatted(goal.Completions == 0 ? item : $"{item} FATE 完成場數".Trim());
                ImGui.TableSetColumnIndex(2);
                if (goal.ItemId != 0) ImGui.TextUnformatted($"{controller.ItemCount(goal.ItemId)} / {goal.Quantity}");
                if (goal.Completions != 0) ImGui.TextUnformatted($"{controller.CompletedIn(goal.Territory)} / {goal.Completions}");
                ImGui.TableSetColumnIndex(3);
                if (config.Preset == 0 && ImGui.SmallButton("移除##goal" + i)) remove = i;
            }
        }
        finally { ImGui.EndTable(); }
        if (remove >= 0) { config.Goals.RemoveAt(remove); changed(); }
    }

    private void DrawOptions()
    {
        if (!ImGui.CollapsingHeader("FATE 行為")) return;
        Toggle("自動等級同步", config.LevelSync, v => config.LevelSync = v);
        Toggle("自動啟動需與 NPC 互動的 FATE", config.StartNpcFates, v => config.StartNpcFates = v);
        Toggle("處理收集型 FATE", config.CollectFateItems, v => config.CollectFateItems = v);
        if (config.CollectFateItems) ImGui.TextDisabled("自動交付由左側 Auto Item Submit 開關控制。");
        Toggle("優先選擇額外獎勵 FATE", config.PreferBonus, v => config.PreferBonus = v);
        Toggle("距離遠時使用坐騎", config.MountForTravel, v => config.MountForTravel = v);
        ReadId("排除 FATE ID", ref excludedFate);
        ImGui.SameLine();
        if (ImGui.SmallButton("新增排除") && excludedFate is > 0 and <= ushort.MaxValue &&
            !config.ExcludedFates.Contains(excludedFate))
        { config.ExcludedFates.Add(excludedFate); changed(); }
        uint remove = 0;
        foreach (uint id in config.ExcludedFates)
            if (ImGui.SmallButton($"移除 {id}")) remove = id;
        if (remove != 0) { config.ExcludedFates.Remove(remove); changed(); }
    }

    private void ZoneCombo(string label, uint selected, Action<uint> set, bool allowCurrent = true)
    {
        var prompt = selected == 0 && !allowCurrent ? "選擇區域" : controller.ZoneName(selected);
        if (!ImGui.BeginCombo(label, prompt)) return;
        try
        {
            if (allowCurrent && ImGui.Selectable("目前區域", selected == 0)) { set(0); changed(); }
            foreach (uint id in controller.UnlockedZones)
                if (ImGui.Selectable(controller.ZoneName(id) + "##" + id, id == selected)) { set(id); changed(); }
        }
        finally { ImGui.EndCombo(); }
    }

    private void Toggle(string label, bool current, Action<bool> set)
    {
        if (ImGui.Checkbox(label, ref current)) { set(current); changed(); }
    }

    private static void ReadId(string label, ref uint value)
    {
        int input = (int)Math.Min(value, (uint)int.MaxValue);
        if (ImGui.InputInt(label, ref input)) value = (uint)Math.Max(0, input);
    }
}
