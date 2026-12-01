namespace WayneComboTimer;

[Flags]
internal enum ComboHighlightState
{
    None = 0,
    HonedSteel = 1,
    HonedReavers = 2,
    Reawakened = 4,
    Dancing = 8
}

internal static class ComboHighlightStates
{
    internal static ComboHighlightState FromStatus(uint id) => id switch
    {
        3672 => ComboHighlightState.HonedSteel,
        3772 => ComboHighlightState.HonedReavers,
        3670 => ComboHighlightState.Reawakened,
        1818 or 1819 => ComboHighlightState.Dancing,
        _ => ComboHighlightState.None
    };

    internal static bool? DancerArea(uint action) => action switch
    {
        >= 15989 and <= 15992 => false,
        >= 15993 and <= 15996 => true,
        _ => null
    };
}
