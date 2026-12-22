namespace WayneComboTimer;

public sealed class PanelPreferences
{
    public int Theme { get; set; } = 1;
    public int Opacity { get; set; } = 91;
    public bool Motion { get; set; } = true;
    public int AccentRgb { get; set; } = -1;

    internal int Mode => Theme is 0 or 1 or 2 ? Theme : 1;
    internal int Alpha => Math.Clamp(Opacity, 65, 100);
    internal int Accent => AccentRgb is >= 0 and <= 0xffffff ? AccentRgb
        : Mode == 2 ? 0xc1a0ff : 0x65d5ff;
}

internal static class PanelIndex
{
    internal static readonly string[] Themes = ["Classic", "Midnight Glass", "Amethyst Glass"];
    private static readonly string[] Keywords = [
        "連段 連擊 倒數 技能 圖示", "敵人 敵對列表 血量 百分比", "敵人 敵對列表 減益 狀態", "距離",
        "個人 減益 放大", "幀率 畫格", "延遲 網路", "物件 模型 縮放 大小", "移速 移動速度 加速 黑名單", "",
        "染色 預覽 放大", "輸入法", "自動修理 裝備", "對話 跳過", "過場 動畫 劇情 跳過", "招募 單頁 數量",
        "黑屏 淡入淡出", "詠唱 減速", "釣魚", "疾跑 衝刺", "返回", "穿牆 碰撞", "傳送", "鏡頭 視距 視野 FOV",
        "危命 任務 自動", "前置 依賴", "餵食 野菜", "拒絕 交易", "副本 退出 進入", "分流 切換", "陸行鳥 召喚", "交付 遞交 物品"
    ];

    internal static string Entry(int id, string category, string name) =>
        category + " " + name + " " + ((uint)id < Keywords.Length ? Keywords[id] : "");
    internal static bool Match(string entry, string[] words)
    {
        foreach (var word in words)
            if (!entry.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    internal static float Step(float value, bool on, float dt, bool motion)
    {
        float target = on ? 1 : 0;
        if (!motion || value == target) return target;
        float delta = Math.Clamp(dt * 8, 0, 1);
        return on ? Math.Min(1, value + delta) : Math.Max(0, value - delta);
    }
}
