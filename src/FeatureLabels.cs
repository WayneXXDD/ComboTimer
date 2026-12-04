namespace WayneComboTimer;

internal static class FeatureLabels
{
    // Display labels only: persisted feature IDs and original module identities stay stable.
    internal static string For(int feature, string english) => feature switch
    {
        7 => "Object Scale（模組縮放）",
        9 => "Auto Refocus（重新焦點）",
        11 => "Larger IME（輸入法放大）",
        16 => "No UI Fade（移除黒屏）",
        17 => "Walkable Casting（移除詠唱減速）",
        18 => "Fishing Animation（釣魚動畫）",
        19 => "Instant Sprint（即刻衝刺）",
        20 => "Instant Return（即刻返回）",
        21 => "No Clip Mode（無視碰撞）",
        22 => "Instant Teleport（即刻傳送）",
        _ => english,
    };
}
