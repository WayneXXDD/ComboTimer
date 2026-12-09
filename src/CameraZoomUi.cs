using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed class CameraZoomUi(CameraZoomSettings settings,CameraZoomController controller,Action changed)
{
    internal bool Enabled => controller.Enabled;
    internal string? BlockReason => controller.BlockReason;
    internal void SetEnabled(bool enabled) => controller.SetEnabled(enabled);
    private void Changed() { settings.Normalize(); controller.Refresh(); changed(); }
    internal void Draw()
    {
        ImGui.TextWrapped(controller.Status);
        ImGui.Separator();
        bool zoom=settings.ZoomEnabled;
        if (ImGui.Checkbox("調整最大拉遠距離",ref zoom)) { settings.ZoomEnabled=zoom; Changed(); }
        ImGui.BeginDisabled(!zoom);
        float maximum=settings.MaxDistance;
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat("最大距離",ref maximum,20,100,"%.1f",ImGuiSliderFlags.AlwaysClamp))
        { settings.MaxDistance=maximum; Changed(); }
        ImGui.SameLine();
        if (ImGui.Button("預設 20")) { settings.MaxDistance=20; Changed(); }
        ImGui.EndDisabled();
        ImGui.Spacing();
        bool minimumEnabled = settings.MinDistanceEnabled;
        if (ImGui.Checkbox("調整最小拉近距離", ref minimumEnabled))
        {
            settings.MinDistanceEnabled = minimumEnabled;
            Changed();
        }
        ImGui.BeginDisabled(!minimumEnabled);
        float minimumLimit = zoom ? settings.MaxDistance : 20f;
        float minimum = Math.Min(settings.MinDistance, minimumLimit);
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat("最小距離", ref minimum, 0f, minimumLimit, "%.1f", ImGuiSliderFlags.AlwaysClamp))
        {
            settings.MinDistance = minimum;
            Changed();
        }
        ImGui.SameLine();
        if (ImGui.Button("預設 1.5"))
        {
            settings.MinDistance = 1.5f;
            Changed();
        }
        ImGui.EndDisabled();
        ImGui.Spacing();
        bool fov=settings.FovEnabled;
        if (ImGui.Checkbox("調整 FOV",ref fov)) { settings.FovEnabled=fov; Changed(); }
        ImGui.BeginDisabled(!fov);
        float value=settings.Fov;
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat("FOV",ref value,.1f,2,"%.3f",ImGuiSliderFlags.AlwaysClamp))
        { settings.Fov=value; Changed(); }
        ImGui.SameLine();
        if (ImGui.Button("預設 0.780")) { settings.Fov=.78f; Changed(); }
        ImGui.TextUnformatted($"目前設定約 {settings.Fov*180/MathF.PI:F1} 度；數值單位與原視距工具相同。");
        ImGui.EndDisabled();
        ImGui.Separator();
        ImGui.TextWrapped("使用滾輪調整鏡頭。最小距離決定最近能拉到哪裡，最大距離決定最遠能拉到哪裡。");
        ImGui.TextWrapped("關閉功能時，會復原仍由 Nexus 管理的設定，並把超出原本範圍的鏡頭距離移回範圍內。");
        ImGui.TextWrapped("切區時保留目前鏡頭設定；過場、第一人稱與拍照模式暫停寫入，回到一般鏡頭後繼續套用。");
        ImGui.TextWrapped("使用前請先關閉 FFXIVZoomHack。其他鏡頭工具若同時寫入相同設定，數值會互相覆蓋。");
    }
}
