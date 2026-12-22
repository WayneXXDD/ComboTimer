namespace WayneComboTimer;

public sealed class PanelPreferences
{
    public int Theme { get; set; } = PanelIndex.Frost;
    public int Opacity { get; set; } = 85;
    public int Reflection { get; set; } = 50;
    public int Gradient { get; set; } = 50;
    public int Rounding { get; set; } = 12;
    public bool Motion { get; set; } = true;
    public int AccentRgb { get; set; } = -1;
    public int BackgroundRgb { get; set; } = -1;
    public int BorderRgb { get; set; } = -1;

    internal int Mode => (uint)Theme < PanelIndex.Palettes.Length ? Theme : PanelIndex.Frost;
    internal int Alpha => Math.Clamp(Opacity, 40, 100);
    internal float Shine => Math.Clamp(Reflection, 0, 100) / 100f;
    internal float Tint => Math.Clamp(Gradient, 0, 100) / 50f;
    internal int Radius => Math.Clamp(Rounding, 0, 20);
    internal int Accent => AccentRgb is >= 0 and <= 0xffffff ? AccentRgb : PanelIndex.Palettes[Mode].Accent;
    internal int Background => BackgroundRgb is >= 0 and <= 0xffffff ? BackgroundRgb : PanelIndex.Palettes[Mode].Background;
    internal int Border => BorderRgb is >= 0 and <= 0xffffff ? BorderRgb : PanelIndex.Palettes[Mode].Border;

    internal void Select(int id)
    {
        Theme = id;
        if (Mode == 0) return;
        Opacity = PanelIndex.Palettes[Mode].Alpha;
        AccentRgb = BackgroundRgb = BorderRgb = -1;
        Reflection = Gradient = 50;
        Rounding = 12;
    }
}

internal static class PanelIndex
{
    internal const int Frost = 3;
    internal static readonly (string Name, int Background, int Accent, int Border, int Alpha)[] Palettes =
    [
        ("Classic", 0, 0, 0, 100),
        ("Midnight", 0x0b1726, 0x65d5ff, 0x65d5ff, 91),
        ("Amethyst", 0x1b152c, 0xc1a0ff, 0xd2b6ff, 82),
        ("Frost", 0x101926, 0x99dcff, 0xd9c89d, 85),
        ("Jade", 0x041e1f, 0x63efd1, 0xb3ffea, 75),
        ("Champagne", 0x191617, 0xffd791, 0xffdcab, 76),
        ("Rose", 0x291325, 0xffadca, 0xffd5e8, 76)
    ];
    internal static readonly int[] MenuOrder = [Frost, 4, 5, 6, 2, 1, 0];
    private static readonly string[] Keywords = [
        "連段 連擊 倒數 技能 圖示", "敵人 敵對列表 血量 百分比", "敵人 敵對列表 減益 狀態", "距離",
        "個人 減益 放大", "幀率 畫格", "延遲 網路", "物件 模型 縮放 大小", "移速 移動速度 加速 黑名單", "",
        "染色 預覽 放大", "輸入法", "自動修理 裝備", "對話 跳過", "過場 動畫 劇情 跳過", "招募 單頁 數量",
        "黑屏 淡入淡出", "詠唱 減速", "釣魚", "疾跑 衝刺", "返回", "穿牆 碰撞", "傳送", "鏡頭 視距 視野 FOV",
        "危命 任務 自動", "前置 依賴", "餵食 野菜", "拒絕 交易", "副本 退出 進入", "分流 切換", "陸行鳥 召喚", "交付 遞交 物品",
        "確認 出發 排隊", "商店 NPC 購買 價格", "丟棄 背包", "套裝 兵裝庫 整理", "投影台 衣櫃",
        "退本 退出 ctleave", "進島 南島 北島 ctfe", "魔法罐 新月島 ctoc", "輔助職業 排序", "切換職業 ctpjob"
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
