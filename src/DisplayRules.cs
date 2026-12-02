using System.Globalization;
using System.Numerics;

namespace WayneComboTimer;

internal static class DisplayRules
{
    internal static DistanceColorMode DistanceMode(DistanceWidget settings)
        => settings.ColorMode is { } mode && Enum.IsDefined(mode) ? mode :
            settings.TrackTargetBarTextColor ? DistanceColorMode.TargetBar :
            settings.UseDistanceBasedColor ? DistanceColorMode.Distance : DistanceColorMode.Fixed;

    internal static void SetDistanceMode(DistanceWidget settings, DistanceColorMode mode)
    {
        settings.ColorMode = mode;
        settings.TrackTargetBarTextColor = mode == DistanceColorMode.TargetBar;
        settings.UseDistanceBasedColor = mode == DistanceColorMode.Distance;
    }

    internal static Vector4 ComboColor(Vector4 normal, ComboVisualSettings settings, float? seconds)
    {
        if (!settings.WarningEnabled || seconds is not { } value || !float.IsFinite(value) || value <= 0)
            return normal;
        var warning = Math.Max(0, settings.WarningSeconds);
        var critical = Math.Clamp(settings.CriticalSeconds, 0, warning);
        return value <= critical ? settings.CriticalColor : value <= warning ? settings.WarningColor : normal;
    }

    internal static bool NeedsActualHp(EnemyHpSettings settings)
        => settings.UseActualHp || settings.DisplayMode != HpDisplayMode.Percentage;

    internal static double? HpPercent(uint current, uint maximum)
        => maximum == 0 ? null : Math.Clamp(100d * current / maximum, 0, 100);

    internal static string HpLabel(double percentage, uint? current, uint? maximum, EnemyHpSettings settings, bool precise = true)
    {
        var number = Math.Clamp(percentage, 0, 100).ToString("F" + (precise ? Math.Clamp(settings.DecimalPlaces, 0, 2) : 0),
            CultureInfo.InvariantCulture);
        // Hide the decimal suffix only at the displayed 100% endpoint.
        var percent = (number is "100" or "100.0" or "100.00" ? "100" : number) + "%";
        var hp = current?.ToString("N0", CultureInfo.InvariantCulture);
        return settings.DisplayMode switch
        {
            HpDisplayMode.Current => hp ?? "--",
            HpDisplayMode.CurrentAndMaximum => hp is not null && maximum is > 0
                ? hp + " / " + maximum.Value.ToString("N0", CultureInfo.InvariantCulture) : "--",
            HpDisplayMode.PercentageAndCurrent => hp is null ? percent : percent + " (" + hp + ")",
            _ => percent
        };
    }
}

internal sealed class ComboProgress
{
    private uint context;
    private bool viperMode;
    private float previous;
    private float maximum;
    internal void Reset() { context = 0; previous = maximum = 0; }
    internal float Fraction(float? seconds, bool viper, uint actor)
    {
        if (seconds is not { } remaining || !float.IsFinite(remaining) || remaining <= 0 || actor == 0)
        {
            Reset(); return 0;
        }
        if (context != actor || viperMode != viper || remaining > previous + .25f)
        { context = actor; viperMode = viper; maximum = 0; }
        previous = remaining;
        // The native combo window is 30s; the two Viper Honed statuses have a 60s base.
        // A longer observed duration remains valid and expands the bar instead of hiding it.
        maximum = Math.Max(maximum, Math.Max(viper ? 60 : 30, remaining));
        return Math.Clamp(remaining / maximum, 0, 1);
    }
}

internal readonly record struct DebuffGeometry(float X, float Y, float Scale);
internal static class PersonalDebuffLayout
{
    internal static DebuffGeometry FirstRow(int index, int own, float scale)
    {
        own = Math.Clamp(own, 0, 15);
        scale = Math.Clamp(scale, .5f, 4);
        return new(index * 25 + Math.Min(index, own) * (int)((scale - 1) * 25),
            index < own ? -(int)(41 * (scale - 1) / 4.5f) : 0,
            index < own ? scale : 1);
    }
    internal static float SecondRow(int own, float scale) => own > 0 ? (int)(Math.Clamp(scale, .5f, 4) * 41) : 41;
}
