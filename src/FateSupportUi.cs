using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class FateSupportUi(FateSupportSettings settings, FateSupportController controller, FateItemSubmit submission,
    Action changed, Action<Action> onFramework)
{
    internal static string Name(int feature) => feature switch
    {
        FeatureCategories.FateGreens => "Auto Gysahl Greens（自動續餵野菜）",
        FeatureCategories.FateRefuseTrade => "Auto Refuse Trade（自動拒絕交易）",
        FeatureCategories.FateDutyRecovery => "Join / Exit Duty（進入並退出副本）",
        FeatureCategories.FateInstanceSwitch => "Instance Switch（快速切換分流）",
        FeatureCategories.FateChocobo => "Auto Summon Chocobo（自動召喚戰鬥陸行鳥）",
        FeatureCategories.FateItemSubmit => "Auto Item Submit（自動交付）",
        _ => "",
    };

    private int instance;

    internal bool Enabled(int id) => settings.Enabled(id);

    internal void SetEnabled(int id, bool value)
    {
        settings.Enable(id, value);
        changed();
    }

    internal void Draw(int id)
    {
        if (!settings.Enabled(id))
        {
            ImGui.TextDisabled("請先勾選左側功能。");
            return;
        }
        switch (id)
        {
            case FeatureCategories.FateItemSubmit:
                ImGui.TextWrapped("開啟遊戲的物品交付視窗時，依序選齊 1 至 5 欄，再按下交付。手動開啟交付視窗也能使用。");
                ImGui.TextUnformatted(submission.Status);
                Toggle("允許自動選擇及確認高品質物品", settings.SubmitHighQuality, v => settings.SubmitHighQuality = v);
                ImGui.TextDisabled("按住 Shift 可暫停這筆交付，關閉視窗後恢復。");
                break;
            case FeatureCategories.FateGreens:
            case FeatureCategories.FateChocobo:
                ImGui.TextWrapped(id == FeatureCategories.FateGreens
                    ? "陸行鳥已在場且陪伴時間剩 5 分鐘時，自動使用野菜續時。"
                    : "野外停下時召喚戰鬥陸行鳥，陪伴時間剩 5 分鐘時續餵。");
                ImGui.TextUnformatted(controller.ChocoboStatus);
                Number("保留野菜數量（兩項共用）", settings.GreensReserve, 0, 999, v => settings.GreensReserve = v);
                Toggle("採集／製作職業也可用野菜", settings.UseGreensOnNonCombatJobs, v => settings.UseGreensOnNonCombatJobs = v);
                if (id == FeatureCategories.FateChocobo)
                {
                    int stance = settings.ChocoboStance;
                    string[] stances = ["沿用目前姿態", "自由姿態", "攻擊姿態", "治療姿態", "防禦姿態"];
                    if (ImGui.Combo("陸行鳥姿態", ref stance, stances, stances.Length))
                    { settings.ChocoboStance = stance; changed(); }
                }
                break;
            case FeatureCategories.FateRefuseTrade:
                ImGui.TextWrapped("野外自動拒絕別人發來的交易，自己發起的交易照常操作。");
                ImGui.TextUnformatted(controller.TradeStatus);
                Number("拒絕延遲（毫秒）", settings.TradeDelayMilliseconds, 0, 5000, v => settings.TradeDelayMilliseconds = v);
                break;
            case FeatureCategories.FateDutyRecovery:
                ImGui.TextWrapped("以解除限制的單人方式進入伊弗利特討伐戰，再返回原本的野外區域。");
                ImGui.TextUnformatted(controller.DutyStatus);
                Toggle("Auto FATE 卡戰鬥時自動執行", settings.AutoRecoverDuringFate, v => settings.AutoRecoverDuringFate = v);
                if (settings.AutoRecoverDuringFate)
                    Number("脫不了戰的等待秒數", settings.StuckCombatSeconds, 15, 180, v => settings.StuckCombatSeconds = v);
                ImGui.BeginDisabled(controller.Busy);
                if (ImGui.Button("執行一次")) onFramework(() => controller.TryDuty(false, Environment.TickCount64));
                ImGui.EndDisabled();
                ImGui.TextDisabled("/ctfate recover");
                break;
            case FeatureCategories.FateInstanceSwitch:
                ImGui.TextWrapped("切到同一張野外地圖的分流。離以太之光太遠時會先用遊戲的傳送。");
                ImGui.TextUnformatted(controller.InstanceStatus);
                ImGui.TextUnformatted(controller.Instance == 0 ? "此處沒有分流編號" : $"目前分流 {controller.Instance}");
                Toggle("Auto FATE 在單區／主副區找不到目標時換線", settings.AutoSwitchDuringFate, v => settings.AutoSwitchDuringFate = v);
                Number("目標分流（0 為下一個）", instance, 0, 9, v => instance = v);
                ImGui.BeginDisabled(controller.Busy);
                if (ImGui.Button("切換分流"))
                {
                    int selected = instance;
                    onFramework(() => controller.TrySwitch(selected, false, Environment.TickCount64));
                }
                ImGui.EndDisabled();
                ImGui.TextDisabled("/ctfate line [1-9]");
                break;
        }
    }

    private void Toggle(string text, bool value, Action<bool> change)
    {
        if (ImGui.Checkbox(text, ref value)) { change(value); changed(); }
    }

    private void Number(string text, int value, int minimum, int maximum, Action<int> change)
    {
        if (ImGui.InputInt(text, ref value)) { change(Math.Clamp(value, minimum, maximum)); changed(); }
    }
}
