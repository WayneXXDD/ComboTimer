using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class SecretUi(SecretSettings settings, SecretController controller, Action changed)
{
    internal bool Enabled(int feature) => controller.Enabled(feature);
    internal string? BlockReason(int feature) => controller.BlockReason(feature);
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
                { settings.Fishing.PauseWhenPlayersAround=pause; changed(); }
                ImGui.TextWrapped("釣魚時依 FDR 的完整 96 筆動畫清單處理，結束釣魚或關閉功能後解除攔截。"); break;
            case 2:
                ImGui.TextWrapped("使用 FDR 的即刻疾跑流程，包含對應場景的疾跑變體。使用左側開關，沒有額外設定。"); break;
            case 3:
                ImGui.TextWrapped("使用原本的返回按鍵。保留返回冷卻，依 FDR 預設在 PvP、等待任務或附近有其他玩家時使用原本的返回流程。沒有額外設定。"); break;
            case 4:
                ImGui.TextWrapped("啟用無視碰撞模式。使用左側開關，沒有額外設定。"); break;
        }
    }
}
