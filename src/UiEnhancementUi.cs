using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class UiEnhancementUi(UiEnhancementController controller, ImeSettings ime, Action changed)
{
    internal bool Enabled(int feature) => controller.Enabled(feature);
    internal string? BlockReason(int feature) => controller.BlockReason(feature);
    internal void SetEnabled(int feature, bool value) => controller.SetEnabled(feature, value);

    internal void Draw(int feature)
    {
        ImGui.TextWrapped(controller.Status(feature));
        ImGui.Separator();
        if (feature == 0)
        {
            ImGui.TextWrapped("放大遊戲染色視窗的角色預覽，並調整裝備欄與勾選框的位置。");
            ImGui.TextWrapped("沒有額外參數。停用或卸載時會還原仍由 Nexus 控制的版面。");
        }
        else
        {
            float scale = ime.Scale;
            ImGui.SetNextItemWidth(160);
            if (ImGui.InputFloat("輸入法倍率", ref scale, .1f, .5f, "%.2f") &&
                float.IsFinite(scale) && scale >= .1f && scale <= 10f)
            { ime.Scale = scale; ime.ImportComplete = true; changed(); }
            if (ImGui.Button("還原 2x")) { ime.Scale = 2; ime.ImportComplete = true; changed(); }
            ImGui.TextWrapped("支援 0.1x 至 10x。只調整目前使用中的遊戲文字輸入框內的輸入法元件。");
            ImGui.TextWrapped("不會修改 Windows 系統輸入法，也不會改動其他 HUD 字體。");
            ImGui.TextWrapped("離開輸入框、停用或卸載後，會還原仍由 Nexus 控制的倍率。");
            if (ime.ImportMessage.Length != 0) ImGui.TextWrapped(ime.ImportMessage);
        }
        ImGui.Separator();
        ImGui.TextWrapped("啟用前請關閉 DR / FDR 的同名模組。若剛由 DR 接手，重新開啟相關遊戲視窗可取得原生版面。");
        if (controller.Faulted(feature) && controller.BlockReason(feature) is null &&
            ImGui.Button("重試並啟用")) controller.SetEnabled(feature, true);
    }
}
