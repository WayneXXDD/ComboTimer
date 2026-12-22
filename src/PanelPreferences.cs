namespace WayneComboTimer;

public sealed class PanelPreferences
{
    public int Theme { get; set; } = PanelIndex.Frost;
    public int Opacity { get; set; } = 85;
    public int Reflection { get; set; } = 50;
    public int Gradient { get; set; } = 50;
    public int Rounding { get; set; } = 12;
    public bool CompactView { get; set; }
    public bool Motion { get; set; } = true;
    public int AccentRgb { get; set; } = -1;
    public int BackgroundRgb { get; set; } = -1;
    public int BorderRgb { get; set; } = -1;

    public long Favorites { get; set; }
    public int LayoutVersion { get; set; }
    internal bool Starred(int id) => (Favorites & (1L << id)) != 0;
    internal void ToggleStar(int id) => Favorites ^= 1L << id;
    internal int Mode => Theme switch
    {
        0 => 0,
        PanelIndex.Frost when LayoutVersion == 0 && Opacity == 85 && Reflection == 50 &&
            Gradient == 50 && Rounding == 12 && AccentRgb == -1 && BorderRgb == -1 &&
            BackgroundRgb == -1 && Motion => PanelIndex.Gold,
        PanelIndex.Frost => PanelIndex.Frost,
        _ => PanelIndex.Gold,
    };
    internal void Upgrade()
    {
        if (LayoutVersion != 0) return;
        int next = Mode;
        if (Theme == PanelIndex.Frost && next == PanelIndex.Gold) Opacity = 94;
        Theme = next;
        LayoutVersion = 1;
    }
    internal int Alpha => Math.Clamp(Opacity, 40, 100);
    internal float Shine => Math.Clamp(Reflection, 0, 100) / 100f;
    internal float Tint => Math.Clamp(Gradient, 0, 100) / 50f;
    internal int Radius => Math.Clamp(Rounding, 0, 20);
    internal int Accent => AccentRgb is >= 0 and <= 0xffffff ? AccentRgb : PanelIndex.Palettes[Mode].Accent;
    internal int Background => BackgroundRgb is >= 0 and <= 0xffffff ? BackgroundRgb : PanelIndex.Palettes[Mode].Background;
    internal int Border => BorderRgb is >= 0 and <= 0xffffff ? BorderRgb : PanelIndex.Palettes[Mode].Border;

    internal void Select(int id)
    {
        LayoutVersion = 1;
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
    internal const int Gold = 7;
    internal static readonly Dictionary<int,(string Name, int Background, int Accent, int Border, int Alpha)> Palettes = new()
    {
        [0] = ("Classic", 0, 0, 0, 100),
        [Frost] = ("Frost", 0x101926, 0x99dcff, 0xd9c89d, 85),
        [Gold] = ("Obsidian Gold", 0x101011, 0xffd459, 0xffcf68, 94)
    };
    internal static readonly int[] MenuOrder = [Gold, Frost, 0];
    internal static (float Rail, float List) Widths(float width, float unit)
    {
        if (width < 650 * unit) return (0, 0);
        float rail = width >= 890 * unit ? Math.Clamp(width * .17f, 203 * unit, 300 * unit) : 0;
        return (rail, Math.Clamp(width * (rail > 0 ? .29f : .39f), 260 * unit, 490 * unit));
    }
    private static readonly string[] Keywords = [
        "連段 連擊 倒數 技能 圖示", "敵人 敵對列表 血量 百分比", "敵人 敵對列表 減益 狀態", "距離",
        "個人 減益 放大", "幀率 畫格", "延遲 網路", "物件 模型 縮放 大小", "移速 移動速度 加速 黑名單", "",
        "染色 預覽 放大", "輸入法", "自動修理 裝備", "對話 跳過", "過場 動畫 劇情 跳過", "招募 單頁 數量",
        "黑屏 淡入淡出", "詠唱 減速", "釣魚", "疾跑 衝刺", "返回", "穿牆 碰撞", "傳送", "鏡頭 視距 視野 FOV",
        "危命 任務 自動", "前置 依賴", "餵食 野菜", "拒絕 交易", "副本 退出 進入", "分流 切換", "陸行鳥 召喚", "交付 遞交 物品",
        "", "商店 NPC 購買 價格", "丟棄 背包", "套裝 兵裝庫 整理", "投影台 衣櫃",
    ];

    internal static string Entry(int id, string category, string name) =>
        category + " " + name + " " + ((uint)id < Keywords.Length ? Keywords[id] : "");
    internal static bool Match(string entry, string[] words)
    {
        foreach (var word in words)
            if (!entry.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    internal static int Columns(float width, float height, float gap)
        => Math.Clamp((int)((width + gap) / (16 * Math.Max(1, height) + gap)), 1, 3);

    internal static float Step(float value, bool on, float dt, bool motion)
    {
        float target = on ? 1 : 0;
        if (!motion || value == target) return target;
        float delta = Math.Clamp(dt * 8, 0, 1);
        return on ? Math.Min(1, value + delta) : Math.Max(0, value - delta);
    }
}
