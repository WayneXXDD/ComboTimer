using System.Globalization;
using System.Numerics;

namespace WayneComboTimer;

internal static class DisplayRules
{
    // A null host follows the game's combined or split target bar.
    internal static string? FixedDistanceHost(DistanceWidget widget) => widget.UIAttachType switch
    {
        1 or 4 => "_ScreenText",
        3 => "_FocusTargetInfo",
        0 when widget.ApplicableTargetType == 2 => "_FocusTargetInfo",
        0 when widget.ApplicableTargetType is 3 or 4 or 5 => "_ScreenText",
        _ => null
    };

    internal static bool MayShowDistance(DistanceWidget widget, string host, bool combat, string? fixedHost)
        => widget.Enabled && !(combat ? widget.HideInCombat : widget.HideOutOfCombat)
            && (fixedHost != null ? host == fixedHost : host is "_TargetInfo" or "_TargetInfoMainTarget");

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
        if (settings.DisplayMode == HpDisplayMode.Current)
            return current?.ToString("N0", CultureInfo.InvariantCulture) ?? "--";
        if (settings.DisplayMode == HpDisplayMode.CurrentAndMaximum)
            return current is { } hp && maximum is > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{hp:N0} / {maximum.Value:N0}") : "--";

        var format = (precise ? settings.DecimalPlaces : 0) switch
        {
            <= 0 => "F0",
            1 => "F1",
            _ => "F2"
        };
        // The clamped value is at most "100.00" in the invariant culture.
        // Format directly into the label instead of creating an intermediate number string.
        Span<char> buffer = stackalloc char[16];
        if (!Math.Clamp(percentage, 0, 100).TryFormat(buffer, out int length, format, CultureInfo.InvariantCulture))
            throw new FormatException("HP percentage exceeded its display buffer.");
        if (buffer[..length] is "100.0" or "100.00") length = 3;
        buffer[length++] = '%';
        return settings.DisplayMode == HpDisplayMode.PercentageAndCurrent && current is { } value
            ? string.Create(CultureInfo.InvariantCulture, $"{buffer[..length]} ({value:N0})") : new string(buffer[..length]);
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
