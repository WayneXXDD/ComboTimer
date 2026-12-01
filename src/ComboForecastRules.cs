namespace WayneComboTimer;

internal sealed partial class ComboHintCatalog
{
    private static readonly Func<uint, uint> FutureIdentity = static id => id;
    private static readonly Func<uint, bool> FutureCandidates = static _ => true;

    // First identify what is usable NOW, then forecast one stage AFTER that action. Never invoke
    // a replacement plugin with invented game memory, and never use today's glow as tomorrow's glow.
    internal int FillPreview(in ComboChainContext c, uint job, byte level, Span<uint> output,
        Func<uint, uint> adjust, Func<uint, bool> highlighted)
    {
        if (output.IsEmpty) return 0;
        Span<uint> current = stackalloc uint[8];
        int currentCount = FillNext(c, job, level, current, adjust, highlighted);
        if (currentCount == 0) return 0;
        Span<uint> agreed = stackalloc uint[8];
        Span<uint> after = stackalloc uint[8];
        int agreedCount = 0;
        for (int i = 0; i < currentCount; i++)
        {
            int count = ForecastAfter(c, job, level, current[i], after);
            // A random proc, unknown charge, or unresolved branch must not invent a future icon.
            if (count == 0) return CopyChoices(current[..currentCount], output);
            if (i == 0) { agreedCount = count; after[..count].CopyTo(agreed); }
            else if (!SameChoices(agreed[..agreedCount], after[..count]))
                return CopyChoices(current[..currentCount], output);
        }
        return CopyChoices(agreed[..agreedCount], output);
    }

    private static int CopyChoices(ReadOnlySpan<uint> source, Span<uint> output)
    {
        int count = Math.Min(source.Length, output.Length);
        source[..count].CopyTo(output);
        return count;
    }

    private static bool SameChoices(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b)
    {
        if (a.Length != b.Length) return false;
        foreach (uint id in a) if (!b.Contains(id)) return false;
        return true;
    }

    private int ForecastAfter(in ComboChainContext c, uint job, byte level, uint action, Span<uint> output)
    {
        uint key = Canonical(action);
        if (job == 41)
        {
            // Screenshots: after the starter the hotbar already contains stage 2. Existing matching
            // venom reveals stage 3 BEFORE stage 2 is pressed. Without venom keep the two stage-2 choices.
            if (action == 34608 && !c.Has(ComboHighlightState.Flankstung | ComboHighlightState.Flanksbane) ||
                action == 34609 && !c.Has(ComboHighlightState.Hindstung | ComboHighlightState.Hindsbane) ||
                action is 34616 or 34617 && !c.Has(ComboHighlightState.Grimhunters | ComboHighlightState.Grimskins))
                return 0;
            var after = c with { NativeAction = action, NativeActive = true, LastGcd = action, RecentGcd = true };
            return ViperNext(after, level, output, FutureIdentity, FutureCandidates);
        }
        if (job == 38)
        {
            if (c.Has(ComboHighlightState.Dancing))
            {
                if (c.DanceStep is < 1 or > 4) return 0; // The finish may grant optional follow-ups.
                byte required = c.Has(ComboHighlightState.TechnicalDance) ? (byte)4 : (byte)2;
                if (c.DanceIndex + 1 >= required)
                    return Future([required == 4 ? 16004u : 16003u], job, level, output);
                if (c.DanceNext is < 1 or > 4) return 0;
                return Future([15998u + c.DanceNext], job, level, output);
            }
            if (action is 15989 or 15990 or 15993 or 15994) return 0; // The proc rolls on execution.
            var consumed = action is 15991 or 15995 ? ComboHighlightState.DancerSymmetry :
                action is 15992 or 15996 ? ComboHighlightState.DancerFlow : ComboHighlightState.None;
            if (consumed == ComboHighlightState.None) return 0;
            var after = c with { State = c.State & ~consumed, LastGcd = action, RecentGcd = true };
            int remaining = FillNext(after, job, level, output, FutureIdentity, FutureCandidates);
            return remaining > 0 ? remaining : Restart(job, c.Area, level, output);
        }
        if (job == 19)
        {
            if (action == 3539 && Available(16460, job, level)) return Future([16460], job, level, output);
            if (action == 16460) return Future([36918], job, level, output);
            if (action == 36918) return Future([36919], job, level, output);
            if (action == 36919) return Resume(c, job, level, output, ComboHighlightState.SepulchreReady);
            if (action == 25750) return Restart(job, c.Area, level, output);
        }
        if (job == 21 && action == 36925)
            return Resume(c, job, level, output, ComboHighlightState.PrimalRuinationReady);
        if (job == 32)
        {
            if (action == 36929) return Future([36930], job, level, output);
            if (action == 36930) return Resume(c, job, level, output, ComboHighlightState.Delirium);
        }
        if (job == 37)
        {
            if (action == 16147) return Future([16150], job, level, output);
            if (action == 36938) return Future([36939], job, level, output);
            if (action is 16150 or 36939)
                return Resume(c with { GunStep = 0 }, job, level, output);
        }
        if (job == 34)
        {
            if (action is 7480 or 7481 or 7482 or 7484 or 7485 && c.Has(ComboHighlightState.Meikyo))
            {
                if (c.MeikyoStacks == 0) return 0;
                if (c.MeikyoStacks > 1)
                    return Future(c.Area ? [7484, 7485] : [7480, 7481, 7482], job, level, output);
                return Restart(job, c.Area, level, output);
            }
            if (action is 16485 or 16486 or 25782 or 36967 or 36968)
                return Resume(c with { Kaeshi = 0 }, job, level, output,
                    ComboHighlightState.TsubameReady | ComboHighlightState.KaeshiGokenReady |
                    ComboHighlightState.TendoGokenReady | ComboHighlightState.TendoSetsugekkaReady);
        }
        if (job == 39)
        {
            if (action is 24395 or 24396 or 24397)
            {
                if (c.Lemure == 0) return 0;
                if (c.Lemure == 2 && Available(24398, job, level)) return Future([24398], job, level, output);
                if (c.Lemure > 1) return Future(action == 24395 ? [24396] :
                    action == 24396 ? [24395] : [24397], job, level, output);
                return Resume(c with { Lemure = 0 }, job, level, output, ComboHighlightState.Enshrouded);
            }
            if (action == 24398) return 0; // A different post-Communio feature may become ready.
            if (action is 24382 or 24383 or 24384 or 36970 or 36971 or 36972)
            {
                bool execution = action is 36970 or 36971 or 36972;
                byte stacks = execution ? c.ExecutionerStacks : c.SoulStacks;
                if (stacks == 0) return 0;
                if (stacks == 1) return Resume(c, job, level, output,
                    ComboHighlightState.SoulReaver | ComboHighlightState.Executioner);
                return Future(action switch
                {
                    24382 => [24383], 24383 => [24382], 36970 => [36971], 36971 => [36970],
                    36972 => [36972], _ => [24384]
                }, job, level, output);
            }
        }
        if (job == 31)
        {
            if (action == 36981) return Resume(c, job, level, output, ComboHighlightState.ExcavatorReady);
            if (action is 7410 or 36978 or 16497)
            {
                if (c.OverheatStacks == 0) return 0;
                if (c.OverheatStacks == 1) return Resume(c, job, level, output, ComboHighlightState.Overheated);
                return Future([action], job, level, output);
            }
        }
        if (job == 35) return RedMageForecast(c, action, level, output);
        if (!BasicChainAction(job, key)) return NativeAfter(action, job, level, output);
        int nextCount = NativeAfter(action, job, level, output);
        if (nextCount > 0) return nextCount;
        // Learned final stages restart their own basic action family, never an unrelated burst cycle.
        if (job is 22 or 4)
        {
            if (key == 16477 && Available(25770, job, level)) return Future([25770], job, level, output);
            if (key == 36952 && Available(16479, job, level)) return Future([16479], job, level, output);
        }
        return Restart(job, ComboHighlightStates.BasicArea(action) ?? c.Area, level, output);
    }

    private int RedMageForecast(in ComboChainContext c, uint action, byte level, Span<uint> output)
    {
        if (action is 7525 or 7526 or 16530) return NativeAfter(action, 35, level, output);
        if (action is 7527 or 7528 or 7529 or 45960 or 45961 or 45962 or 7530 or 37002 or 37003)
        {
            if (!c.ManaKnown) return 0;
            int cost = action is 7527 or 45960 or 7530 ? 20 : 15;
            int white = c.WhiteMana, black = c.BlackMana, free = c.SwordplayStacks;
            if (free > 0) free--;
            else
            {
                if (white < cost || black < cost) return 0;
                white -= cost; black -= cost;
            }
            if (action is 7529 or 45962 or 37003)
            {
                if (c.ManaStacks == 2) return Future([7525, 7526], 35, level, output);
                return 0;
            }
            if (action is 7530 or 37002)
                return free > 0 || white >= 15 && black >= 15 ?
                    Future([action == 7530 ? 37002u : 37003u], 35, level, output) : 0;
            bool enchanted = free > 0 || white >= 15 && black >= 15;
            uint next = action switch
            {
                45960 => enchanted ? 45961u : 7512u, 45961 => enchanted ? 45962u : 7516u,
                7527 => enchanted ? 7528u : 7512u, _ => enchanted ? 7529u : 7516u
            };
            return Future([next], 35, level, output);
        }
        if (action is 7504 or 7512) return NativeAfter(action, 35, level, output);
        // A plain finisher/restart may be enchanted by changing mana; don't guess its future replacement.
        return 0;
    }

    private int NativeAfter(uint action, uint job, byte level, Span<uint> output) =>
        Fill(action, true, job, level, ComboHighlightStates.BasicArea(action) ?? false, output, FutureIdentity);

    private int Resume(in ComboChainContext c, uint job, byte level, Span<uint> output,
        ComboHighlightState consumed = ComboHighlightState.None)
    {
        bool parkedBasic = c.NativeActive && BasicChainAction(job, Canonical(c.NativeAction));
        var after = c with { State = c.State & ~consumed, LastGcd = 0, RecentGcd = false,
            NativeAction = parkedBasic ? c.NativeAction : 0, NativeActive = parkedBasic };
        int count = FillNext(after, job, level, output, FutureIdentity, FutureCandidates);
        return count > 0 ? count : Restart(job, c.Area, level, output);
    }

    private int Restart(uint job, bool area, byte level, Span<uint> output)
    {
        uint root = job switch
        {
            1 or 19 => area ? 7381u : 9u, 3 or 21 => area ? 41u : 31u,
            32 => area ? 3621u : 3617u, 37 => area ? 16141u : 16137u,
            4 or 22 => area ? 86u : 75u, 29 or 30 => area ? 2254u : 2240u,
            34 => area ? 7483u : 7477u, 39 => area ? 24376u : 24373u,
            31 => 2866, 38 => area ? 15993u : 15989u, 43 => 44879, _ => 0
        };
        return root == 0 ? 0 : Future([root], job, level, output);
    }

    private int Future(ReadOnlySpan<uint> ids, uint job, byte level, Span<uint> output) =>
        Choices(ids, job, level, output, FutureIdentity);

    private bool Available(uint action, uint job, byte level) =>
        actions.TryGetValue(action, out var data) && data.Available(job, level);

    private static bool BasicChainAction(uint job, uint canonical) => job switch
    {
        1 or 19 => canonical is 9 or 15 or 21 or 7381 or 16457,
        3 or 21 => canonical is 31 or 37 or 42 or 45 or 41 or 16462,
        32 => canonical is 3617 or 3623 or 3632 or 3621 or 16468,
        37 => canonical is 16137 or 16139 or 16145 or 16141 or 16149,
        4 or 22 => canonical is 75 or 78 or 87 or 84 or 88 or 3554 or 3556 or 36952 or 86 or 7397 or 16477,
        29 or 30 => canonical is 2240 or 2242 or 2255 or 3563 or 2254 or 16488,
        34 => canonical is 7477 or 7478 or 7479 or 7480 or 7481 or 7482 or 7483 or 7484 or 7485,
        39 => canonical is 24373 or 24374 or 24375 or 24376 or 24377,
        31 => canonical is 2866 or 2868 or 2873,
        43 => canonical is 44879 or 44883 or 44885,
        _ => false
    };
}
