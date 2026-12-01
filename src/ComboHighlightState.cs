namespace WayneComboTimer;

[Flags]
internal enum ComboHighlightState : ulong
{
    None = 0, HonedSteel = 1UL << 0, HonedReavers = 1UL << 1, Reawakened = 1UL << 2,
    Dancing = 1UL << 3, TechnicalDance = 1UL << 4,
    Flankstung = 1UL << 5, Flanksbane = 1UL << 6, Hindstung = 1UL << 7, Hindsbane = 1UL << 8,
    Grimhunters = 1UL << 9, Grimskins = 1UL << 10, HuntersInstinct = 1UL << 11, Swiftscaled = 1UL << 12,
    DancerSymmetry = 1UL << 13, DancerFlow = 1UL << 14,
    AtonementReady = 1UL << 15, SupplicationReady = 1UL << 16, SepulchreReady = 1UL << 17,
    PrimalRuinationReady = 1UL << 18, Meikyo = 1UL << 19,
    SoulReaver = 1UL << 20, Executioner = 1UL << 21, Enshrouded = 1UL << 22,
    EnhancedGibbet = 1UL << 23, EnhancedGallows = 1UL << 24,
    EnhancedVoid = 1UL << 25, EnhancedCross = 1UL << 26,
    Overheated = 1UL << 27, ExcavatorReady = 1UL << 28, Delirium = 1UL << 29, TsubameReady = 1UL << 30,
    KaeshiGokenReady = 1UL << 31, TendoGokenReady = 1UL << 32, TendoSetsugekkaReady = 1UL << 33
}

internal readonly record struct ComboChainContext(uint NativeAction, bool NativeActive, uint LastGcd,
    bool RecentGcd, bool Area, ComboHighlightState State, byte GunStep = 0, byte ManaStacks = 0,
    byte Lemure = 0, byte DanceStep = 0, byte Kaeshi = 0, byte DanceIndex = 0,
    byte DanceNext = 0, byte MeikyoStacks = 0, byte SoulStacks = 0, byte ExecutionerStacks = 0,
    byte OverheatStacks = 0, byte SwordplayStacks = 0, byte WhiteMana = 0, byte BlackMana = 0,
    bool ManaKnown = false)
{
    internal bool Has(ComboHighlightState flag) => (State & flag) != 0;
    internal uint RecentAction => RecentGcd ? LastGcd : 0;
}

internal static class ComboHighlightStates
{
    internal static ComboHighlightState FromStatus(uint id) => id switch
    {
        3672 => ComboHighlightState.HonedSteel, 3772 => ComboHighlightState.HonedReavers,
        3670 => ComboHighlightState.Reawakened,
        1818 => ComboHighlightState.Dancing,
        1819 => ComboHighlightState.Dancing | ComboHighlightState.TechnicalDance,
        3645 => ComboHighlightState.Flankstung, 3646 => ComboHighlightState.Flanksbane,
        3647 => ComboHighlightState.Hindstung, 3648 => ComboHighlightState.Hindsbane,
        3649 => ComboHighlightState.Grimhunters, 3650 => ComboHighlightState.Grimskins,
        3668 => ComboHighlightState.HuntersInstinct, 3669 => ComboHighlightState.Swiftscaled,
        2693 or 3017 or 1814 or 1816 => ComboHighlightState.DancerSymmetry,
        2694 or 3018 or 1815 or 1817 => ComboHighlightState.DancerFlow,
        1902 => ComboHighlightState.AtonementReady, 3827 => ComboHighlightState.SupplicationReady,
        3828 => ComboHighlightState.SepulchreReady, 3834 => ComboHighlightState.PrimalRuinationReady,
        1233 => ComboHighlightState.Meikyo, 2587 => ComboHighlightState.SoulReaver,
        3858 => ComboHighlightState.Executioner, 2593 => ComboHighlightState.Enshrouded,
        2588 => ComboHighlightState.EnhancedGibbet, 2589 => ComboHighlightState.EnhancedGallows,
        2590 => ComboHighlightState.EnhancedVoid, 2591 => ComboHighlightState.EnhancedCross,
        2688 => ComboHighlightState.Overheated, 3865 => ComboHighlightState.ExcavatorReady,
        1972 => ComboHighlightState.Delirium,
        4216 => ComboHighlightState.TsubameReady, 3852 => ComboHighlightState.KaeshiGokenReady,
        4217 => ComboHighlightState.TendoGokenReady, 4218 => ComboHighlightState.TendoSetsugekkaReady,
        _ => ComboHighlightState.None
    };

    internal static bool? DancerArea(uint action) => BasicArea(action);
    internal static bool? BasicArea(uint action) => action switch
    {
        7381 or 16457 or 41 or 16462 or 3621 or 16468 or 16141 or 16149 or
        86 or 25770 or 7397 or 16477 or 2254 or 16488 or 7483 or 25780 or 7484 or 7485 or
        24376 or 24377 or 24384 or 36972 or 24397 or 2870 or 25786 or 16497 or
        15993 or 15994 or 15995 or 15996 or 7513 or 7530 or 37002 or 37003 or
        >= 34614 and <= 34619 => true,
        9 or 15 or 21 or 3539 or 31 or 37 or 42 or 45 or 3617 or 3623 or 3632 or
        16137 or 16139 or 16145 or 75 or 16479 or 78 or 87 or 36954 or 36955 or
        84 or 88 or 25771 or 25772 or 3554 or 3556 or 36952 or 2240 or 2242 or 2255 or 3563 or
        7477 or 36963 or 7478 or 7479 or 7480 or 7481 or 7482 or
        24373 or 24374 or 24375 or 24382 or 24383 or 36970 or 36971 or 24395 or 24396 or
        2866 or 2868 or 2873 or 7410 or 7411 or 7412 or 7413 or 36978 or
        15989 or 15990 or 15991 or 15992 or 7504 or 7512 or 7516 or 7527 or 7528 or 7529 or
        45960 or 45961 or 45962 or >= 34606 and <= 34613 or 44879 or 44883 or 44885 => false,
        _ => null
    };
}
