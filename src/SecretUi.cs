using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class SecretUi(SecretSettings settings, SecretController controller, Action changed)
{
    internal bool Enabled(int feature) => controller.Enabled(feature);
    internal string? BlockReason(int feature) => null;
    internal void SetEnabled(int feature, bool enabled) => controller.SetEnabled(feature,enabled);
    internal void Draw(int feature)
    {
        ImGui.TextWrapped(controller.Status(feature));
        ImGui.Separator();
        switch (feature)
        {
            case 0:
                ImGui.TextWrapped("移除原本允許移動施法技能的移速懲罰。使用左側開關，沒有額外設定。"); break;
            case 1:
                bool pause=settings.Fishing.PauseWhenPlayersAround;
                if (ImGui.Checkbox("附近有玩家時暫停",ref pause))
                { settings.Fishing.PauseWhenPlayersAround=pause; controller.RefreshPlayers(); changed(); }
                ImGui.TextWrapped("釣魚時依 FDR 的完整 96 筆動畫清單處理，結束釣魚或關閉功能後解除攔截。"); break;
            case 2:
                ImGui.TextWrapped("使用 FDR 的即刻疾跑流程，包含對應場景的疾跑變體。使用左側開關，沒有額外設定。"); break;
            case 3:
                bool returnPause=settings.ReturnPauseWhenPlayersAround;
                if (ImGui.Checkbox("附近有玩家時暫停",ref returnPause))
                { settings.ReturnPauseWhenPlayersAround=returnPause; controller.RefreshPlayers(); changed(); }
                ImGui.TextWrapped("使用原本的返回按鍵。保留返回冷卻。PvP 或等待任務時使用原本流程；附近玩家是否暫停由上方選項控制。"); break;
            case 4:
                ImGui.TextWrapped("啟用無視碰撞模式。使用左側開關，沒有額外設定。"); break;
            case 5:
                bool teleportPause=settings.Teleport.PauseWhenPlayersAround;
                if (ImGui.Checkbox("附近有玩家時暫停",ref teleportPause))
                { settings.Teleport.PauseWhenPlayersAround=teleportPause; controller.RefreshPlayers(); changed(); }
                ImGui.TextWrapped("使用原本的傳送操作。啟用時採用 FDR 的即刻傳送流程；附近有玩家且勾選暫停時，使用遊戲原本的傳送流程。"); break;
        }
    }
}
