using System.Globalization;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class MovementSpeedUi(
    MovementSpeedSettings settings, MovementSpeedController controller, Action changed)
{
    internal bool Enabled => settings.Enabled;
    internal bool Blocked => controller.Blocked;
    internal string? BlockReason => controller.BlockReason;
    internal void SetEnabled(bool enabled) => controller.SetEnabled(enabled);

    internal void Draw()
    {
        ImGui.TextWrapped(controller.Status);
        bool notify = settings.NotifyChat;
        if (ImGui.Checkbox("聊天框提示移速變更", ref notify))
        { settings.NotifyChat = notify; changed(); }
        ImGui.Spacing();
        float normal = settings.DefaultMultiplier;
        float combat = settings.CombatMultiplier;
        ImGui.SetNextItemWidth(180);
        if (ImGui.InputFloat("預設倍率", ref normal, .01f, .1f, "%.2f"))
        {
            settings.DefaultMultiplier = MovementSpeedRules.Normalize(normal);
            changed();
        }
        ImGui.SetNextItemWidth(180);
        if (ImGui.InputFloat("戰鬥中倍率", ref combat, .01f, .1f, "%.2f"))
        {
            settings.CombatMultiplier = MovementSpeedRules.Normalize(combat);
            changed();
        }
        if (ImGui.Button("兩種倍率回到 1.00"))
        {
            settings.DefaultMultiplier = settings.CombatMultiplier = 1f;
            changed();
        }
        ImGui.TextWrapped("1.00 保留遊戲原本的速度計算。未進入戰鬥使用預設倍率，進入戰鬥使用戰鬥中倍率。");
        ImGui.TextWrapped("臨時指令優先於兩種設定；切換區域、登出或重載插件會清除臨時倍率。");
        ImGui.Separator();
        ImGui.TextUnformatted("目前模式: " + controller.Mode);
        ImGui.TextUnformatted("選定倍率: " + controller.SelectedMultiplier.ToString("F2", CultureInfo.InvariantCulture) + "x");
        if (controller.HasTemporary && ImGui.Button("清除臨時倍率，回到自動"))
            controller.ClearTemporary();
        if (controller.Faulted && ImGui.Button("重試移速掛鉤"))
            controller.RequestRetry();

        ImGui.Separator();
        ImGui.TextUnformatted("巨集指令");
        Command("/ctspeed 1", "臨時使用遊戲原本速度");
        Command("/ctspeed 1.10", "臨時使用 1.10 倍率");
        Command("/ctspeed auto", "回到預設 / 戰鬥自動判斷");
        Command("/ctspeed toggle", "切換功能開關");
        Command("/ctspeed off", "關閉並清除臨時倍率");
        Command("/ctspeed status", "顯示目前狀態");
        ImGui.TextWrapped("數字指令及 auto 會開啟此功能。臨時倍率不會覆蓋上面的已儲存設定。");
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
