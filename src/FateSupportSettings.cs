namespace WayneComboTimer;

public sealed class FateSupportSettings
{
    public bool RenewGreens { get; set; }
    public bool RefuseTrade { get; set; }
    public bool RecoverDuty { get; set; }
    public bool SwitchInstance { get; set; }
    public bool SummonChocobo { get; set; }
    public bool SubmitItems { get; set; }
    public bool SubmitHighQuality { get; set; }
    public bool AutoRecoverDuringFate { get; set; } = true;
    public bool AutoSwitchDuringFate { get; set; } = true;
    public bool UseGreensOnNonCombatJobs { get; set; }
    public int TradeDelayMilliseconds { get; set; }
    public int GreensReserve { get; set; }
    public int ChocoboStance { get; set; }
    public int StuckCombatSeconds { get; set; } = 35;

    internal void Normalize()
    {
        TradeDelayMilliseconds = Math.Clamp(TradeDelayMilliseconds, 0, 5000);
        GreensReserve = Math.Clamp(GreensReserve, 0, 999);
        if (ChocoboStance is < 0 or > 4) ChocoboStance = 0;
        StuckCombatSeconds = Math.Clamp(StuckCombatSeconds, 15, 180);
    }

    internal bool Enabled(int id) => id switch
    {
        FeatureCategories.FateGreens => RenewGreens,
        FeatureCategories.FateRefuseTrade => RefuseTrade,
        FeatureCategories.FateDutyRecovery => RecoverDuty,
        FeatureCategories.FateInstanceSwitch => SwitchInstance,
        FeatureCategories.FateChocobo => SummonChocobo,
        FeatureCategories.FateItemSubmit => SubmitItems,
        _ => false,
    };

    internal void Enable(int id, bool value)
    {
        switch (id)
        {
            case FeatureCategories.FateGreens: RenewGreens = value; break;
            case FeatureCategories.FateRefuseTrade: RefuseTrade = value; break;
            case FeatureCategories.FateDutyRecovery: RecoverDuty = value; break;
            case FeatureCategories.FateInstanceSwitch: SwitchInstance = value; break;
            case FeatureCategories.FateChocobo: SummonChocobo = value; break;
            case FeatureCategories.FateItemSubmit: SubmitItems = value; break;
        }
    }
}

internal static class FateSupportRules
{
    internal const int RecoveryDuty = 56;
    internal const int FeedAtSeconds = 300;
    internal static bool UseGreens(bool summon, bool renew, float timeLeft, uint count, int reserve) =>
        float.IsFinite(timeLeft) && timeLeft >= 0 && count > reserve &&
        (timeLeft == 0 ? summon : renew && timeLeft <= FeedAtSeconds);

    internal static int ChooseInstance(int current, int requested, IEnumerable<int> offered)
    {
        var choices = offered.Where(i => i > 0 && i <= 9 && i != current).Order().ToArray();
        if (requested != 0) return choices.Contains(requested) ? requested : 0;
        return choices.FirstOrDefault(i => i > current, choices.FirstOrDefault());
    }

    internal static bool OwnsRecoveryDuty(uint actualDuty, bool unrestricted, bool playerAlone) =>
        actualDuty == RecoveryDuty && unrestricted && playerAlone;

    internal static bool RefuseIncomingTrade(uint openedWith, uint outgoingTo, long now, long protectUntil) =>
        openedWith != 0 && (openedWith != outgoingTo || now >= protectUntil);

    internal static uint StanceAction(int option) => option switch { 1 => 4, 2 => 6, 3 => 7, 4 => 5, _ => 0 };
}
