using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class AutoRefocusUi(AutoRefocusController controller)
{
    internal bool Enabled => controller.Enabled;
    internal string? BlockReason => controller.BlockReason;
    internal void SetEnabled(bool value) => controller.SetEnabled(value);

    internal void Draw()
    {
        ImGui.TextWrapped(controller.Status);
        ImGui.Separator();
        ImGui.TextWrapped("在副本中記住你手動設定的焦點目標。它消失後，同一個對象再次出現時會自動恢復。");
        ImGui.TextWrapped("手動取消或更換焦點目標時，會優先遵從你的操作。切換區域、登出或停用時清除記憶。");
        ImGui.TextWrapped("此功能沒有額外參數；啟用前請先關閉 DR / FDR 的同名模組。");
        if (controller.Faulted && controller.BlockReason is null && ImGui.Button("重試並啟用 Auto Refocus"))
            controller.SetEnabled(true);
    }
}
