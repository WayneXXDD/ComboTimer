using System.Globalization;

namespace WayneComboTimer;

public sealed class MovementSpeedSettings
{
    public bool Enabled { get; set; }
    public bool NotifyChat { get; set; } = true;
    public float DefaultMultiplier { get; set; } = 1f;
    public float CombatMultiplier { get; set; } = 1f;
    public float DutyMultiplier { get; set; } = 1f;

    public HashSet<uint> ExcludedTerritories { get; set; } = new();

    internal bool Excludes(uint id) => id != 0 && ExcludedTerritories.Contains(id);

    internal bool AddTerritory(uint id) => id != 0 && ExcludedTerritories.Add(id);

    public void Normalize()
    {
        ExcludedTerritories ??= new();
        ExcludedTerritories.Remove(0);
        DefaultMultiplier = MovementSpeedRules.Normalize(DefaultMultiplier);
        CombatMultiplier = MovementSpeedRules.Normalize(CombatMultiplier);
        DutyMultiplier = MovementSpeedRules.Normalize(DutyMultiplier);
    }
}

internal static class MovementSpeedRules
{
    internal const float Minimum = .01f;
    internal const float Maximum = 10f;
    internal static bool Valid(float value) => float.IsFinite(value) && value >= Minimum && value <= Maximum;
    internal static float Normalize(float value) => float.IsFinite(value) && value > 0
        ? Math.Clamp(value, Minimum, Maximum) : 1f;
    internal static float Apply(float original, float multiplier)
    {
        if (!float.IsFinite(original) || original <= 0) return original;
        float result = original * Normalize(multiplier);
        return float.IsFinite(result) ? result : original;
    }
}

internal enum MovementSpeedProfile { Default, Combat, Duty, Temporary }

internal static class MovementSpeedContext
{
    // Real PvP matches, duty binding flags and the current content-finder ID are independent signals.
    // The Wolves' Den does not qualify merely because the client reports a PvP area.
    internal static bool IsDuty(bool pvpMatch, bool boundByDuty, bool hasContent)
        => pvpMatch || boundByDuty || hasContent;
}

internal sealed class MovementSpeedSession
{
    internal float? Temporary { get; private set; }
    internal void SetTemporary(float value)
    {
        if (!MovementSpeedRules.Valid(value)) throw new ArgumentOutOfRangeException(nameof(value));
        Temporary = value;
    }
    internal void Clear() => Temporary = null;
    internal MovementSpeedProfile Profile(bool inCombat, bool inDuty)
        => Temporary.HasValue ? MovementSpeedProfile.Temporary
            : inDuty ? MovementSpeedProfile.Duty
            : inCombat ? MovementSpeedProfile.Combat : MovementSpeedProfile.Default;

    private uint? cachedTerritory;
    internal bool Excluded { get; private set; }
    internal void InvalidateTerritory() => cachedTerritory = null;

    internal float SelectForZone(MovementSpeedSettings settings, bool inCombat, bool inDuty, uint territory)
    {
        if (cachedTerritory != territory)
        {
            cachedTerritory = territory;
            Excluded = settings.Excludes(territory);
        }
        if (territory == 0) return 1f;
        if (!Excluded) return Select(settings, inCombat, inDuty);
        Clear();
        return 1f;
    }

    internal float Select(MovementSpeedSettings settings, bool inCombat, bool inDuty = false)
        => MovementSpeedRules.Normalize(Profile(inCombat, inDuty) switch
        {
            MovementSpeedProfile.Temporary => Temporary ?? 1f,
            MovementSpeedProfile.Duty => settings.DutyMultiplier,
            MovementSpeedProfile.Combat => settings.CombatMultiplier,
            _ => settings.DefaultMultiplier,
        });
}

internal enum SpeedCommandKind { Help, On, Off, Toggle, Auto, Status, Temporary, Invalid }
internal readonly record struct SpeedCommand(SpeedCommandKind Kind, float Value = 1f);

internal static class MovementSpeedCommands
{
    internal static SpeedCommand Parse(string? arguments)
    {
        string text = arguments?.Trim() ?? "";
        if (text.Length == 0 || text.Equals("help", StringComparison.OrdinalIgnoreCase))
            return new(SpeedCommandKind.Help);
        if (text.Equals("on", StringComparison.OrdinalIgnoreCase)) return new(SpeedCommandKind.On);
        if (text.Equals("off", StringComparison.OrdinalIgnoreCase)) return new(SpeedCommandKind.Off);
        if (text.Equals("toggle", StringComparison.OrdinalIgnoreCase)) return new(SpeedCommandKind.Toggle);
        if (text.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("reset", StringComparison.OrdinalIgnoreCase)) return new(SpeedCommandKind.Auto);
        if (text.Equals("status", StringComparison.OrdinalIgnoreCase)) return new(SpeedCommandKind.Status);
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
            !float.IsFinite(value)) return new(SpeedCommandKind.Invalid);
        if (value == 0f) return new(SpeedCommandKind.Auto);
        return MovementSpeedRules.Valid(value)
            ? new(SpeedCommandKind.Temporary, value) : new(SpeedCommandKind.Invalid);
    }
}

internal enum MovementSpeedSource { Clear, Active, Unknown, Ambiguous }

internal static class MovementSpeedConflicts
{
    internal static bool IsSource(string name) => name is "DailyRoutines" or "FuckDailyRoutines";
    internal static MovementSpeedSource Resolve(int loaded, bool? enabled, bool querySucceeded)
        => loaded == 0 ? MovementSpeedSource.Clear
            : loaded > 1 ? MovementSpeedSource.Ambiguous
            : !querySucceeded || enabled is null ? MovementSpeedSource.Unknown
            : enabled.Value ? MovementSpeedSource.Active : MovementSpeedSource.Clear;
}
