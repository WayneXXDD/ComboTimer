using System.Numerics;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace WayneComboTimer;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public IndependentSettings Independent { get; set; } = new();
    public int Version { get; set; } = 1;
    public bool[] Modules { get; set; } = [true, false, false, false, false, false, false];
    public PanelPreferences Panel { get; set; } = new();
    public bool Collapsed { get; set; }
    public Vector2 WindowSize { get; set; } = new(920, 680);
    public EnemyHpSettings EnemyHp { get; set; } = new();
    public EnemyDebuffSettings EnemyDebuffs { get; set; } = new();
    public PersonalDebuffSettings PersonalDebuffs { get; set; } = new();
    public DistanceSettings Distance { get; set; } = new();
    public FpsSettings Fps { get; set; } = new();
    public ObjectScaleSettings ObjectScale { get; set; } = new();
    public MovementSpeedSettings MovementSpeed { get; set; } = new();
    public DyePreviewSettings DyePreview { get; set; } = new();
    public ImeSettings Ime { get; set; } = new();
    public RoutineToolsSettings RoutineTools { get; set; } = new();
    public SecretSettings Secret { get; set; } = new();
    public CameraZoomSettings CameraZoom { get; set; } = new();
    public FateFarmSettings FateFarm { get; set; } = new();
    public PingSettings Ping { get; set; } = new();
    public NextComboSettings NextCombo { get; set; } = new();
    public ComboVisualSettings ComboVisual { get; set; } = new();
    public bool AlwaysVisible { get; set; }
    public bool NoComboText { get; set; }
    public int FontSize { get; set; } = 12;
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    public Vector4 Color { get; set; } = Vector4.One;
    public Vector4 EdgeColor { get; set; } = new(240 / 255f, 142 / 255f, 55 / 255f, 1);
    public bool LeadingZero { get; set; } = true;
    public int DecimalPlaces { get; set; } = 2;
    public bool UseScreenText { get; set; }

    internal static Configuration Load(IDalamudPluginInterface pi)
    {
        var settings = pi.GetPluginConfig() as Configuration ?? new Configuration();
        settings.Panel ??= new();
        settings.Independent ??= new();
        settings.Independent.Migrate(settings.Panel);
        settings.Normalize();
        if (settings.Version < 5)
        {
            settings.Version = 5;
            pi.SavePluginConfig(settings);
        }
        return settings;
    }

    internal void Normalize()
    {
        Modules = NormalizeModules(Modules);
        ObjectScale ??= new(); ObjectScale.Normalize();
        MovementSpeed ??= new(); MovementSpeed.Normalize();
        DyePreview ??= new(); Ime ??= new(); Ime.Normalize();
        RoutineTools ??= new(); RoutineTools.Normalize();
        Secret ??= new(); Secret.Normalize();
        CameraZoom ??= new(); CameraZoom.Normalize();
        FateFarm ??= new(); FateFarm.Normalize();
        EnemyHp ??= new(); EnemyDebuffs ??= new(); PersonalDebuffs ??= new();
        Distance ??= new(); Fps ??= new(); Ping ??= new(); ComboVisual ??= new(); NextCombo ??= new();
        ComboHintLayout.InitializePlacement(new Vector2(-45f + OffsetX, 15f + OffsetY), NextCombo);
        Distance.DistanceWidgetConfigs ??= [];
        Distance.DistanceWidgetConfigs.RemoveAll(w => w is null);
        foreach (var widget in Distance.DistanceWidgetConfigs)
        {
            widget.Filters ??= new();
            DisplayRules.SetDistanceMode(widget, DisplayRules.DistanceMode(widget));
        }
        EnemyHp.DecimalPlaces = Math.Clamp(EnemyHp.DecimalPlaces, 0, 2);
        if (!Enum.IsDefined(EnemyHp.DisplayMode)) EnemyHp.DisplayMode = HpDisplayMode.Percentage;
        EnemyHp.LowHpThreshold = float.IsFinite(EnemyHp.LowHpThreshold)
            ? Math.Clamp(EnemyHp.LowHpThreshold, 0, 100) : 20;
        ComboVisual.WarningSeconds = float.IsFinite(ComboVisual.WarningSeconds)
            ? Math.Clamp(ComboVisual.WarningSeconds, 0, 300) : 10;
        ComboVisual.CriticalSeconds = float.IsFinite(ComboVisual.CriticalSeconds)
            ? Math.Clamp(ComboVisual.CriticalSeconds, 0, ComboVisual.WarningSeconds) : 5;
        ComboVisual.ProgressWidth = float.IsFinite(ComboVisual.ProgressWidth)
            ? Math.Clamp(ComboVisual.ProgressWidth, 16, 600) : 120;
        ComboVisual.ProgressHeight = float.IsFinite(ComboVisual.ProgressHeight)
            ? Math.Clamp(ComboVisual.ProgressHeight, 1, 40) : 5;
        if (!float.IsFinite(ComboVisual.ProgressOffset.X) || !float.IsFinite(ComboVisual.ProgressOffset.Y))
            ComboVisual.ProgressOffset = Vector2.Zero;
        EnemyDebuffs.Enabled = Modules[2];
        Fps.Enable = Modules[5];
    }

    internal static bool[] NormalizeModules(bool[]? modules)
    {
        var result = new bool[7];
        result[0] = true;
        if (modules != null)
            Array.Copy(modules, result, Math.Min(result.Length, modules.Length));
        return result;
    }
}
