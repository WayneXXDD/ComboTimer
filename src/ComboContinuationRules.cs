namespace WayneComboTimer;

internal sealed partial class ComboHintCatalog
{
    // Only candidates belonging to the current chain enter this method. A highlight elsewhere on the
    // hotbar is not a rotation recommendation and cannot select an unrelated spell or burst cooldown.
    internal int FillNext(in ComboChainContext c, uint job, byte level, Span<uint> output,
        Func<uint, uint> adjust, Func<uint, bool> highlighted)
    {
        if (output.IsEmpty || !SupportedJobs.Contains(job)) return 0;
        uint last = c.RecentAction;
        if (job == 41) return ViperNext(c, level, output, adjust, highlighted);
        if (job == 38)
        {
            if (c.Has(ComboHighlightState.Dancing))
            {
                // Gauge values 1..4 identify the required step; 0 after the dance is complete.
                if (c.DanceStep == 0 && c.DanceIndex < (c.Has(ComboHighlightState.TechnicalDance) ? 4 : 2)) return 0;
                uint dance = c.DanceStep is >= 1 and <= 4 ? 15998u + c.DanceStep :
                    c.Has(ComboHighlightState.TechnicalDance) ? 16004u : 16003u;
                return Choices([dance], job, level, output, adjust);
            }
            Span<uint> procs = stackalloc uint[2];
            int n = 0;
            if (c.Has(ComboHighlightState.DancerSymmetry)) procs[n++] = c.Area ? 15995u : 15991u;
            if (c.Has(ComboHighlightState.DancerFlow)) procs[n++] = c.Area ? 15996u : 15992u;
            int available = Choices(procs[..n], job, level, output, adjust);
            if (available > 0) return available;
        }
        if (job == 19)
        {
            uint step = last switch
            {
                3539 when c.Has(ComboHighlightState.AtonementReady) => 16460,
                16460 when c.Has(ComboHighlightState.SupplicationReady) => 36918,
                36918 when c.Has(ComboHighlightState.SepulchreReady) => 36919,
                _ => 0
            };
            if (step != 0) return Choices([step], job, level, output, adjust);
            // Confiteor/Blade sequence uses the native combo edges below.
        }
        if (job == 21 && last == 25753 && c.Has(ComboHighlightState.PrimalRuinationReady))
            return Choices([36925], job, level, output, adjust);
        if (job == 32 && c.Has(ComboHighlightState.Delirium))
        {
            uint step = last == 36928 ? 36929u : last == 36929 ? 36930u : 0;
            if (step != 0) return Choices([step], job, level, output, adjust);
        }
        if (job == 37 && c.GunStep is >= 1 and <= 4)
        {
            uint step = c.GunStep switch { 1 => 16147, 2 => 16150, 3 => 36938, _ => 36939 };
            return Choices([step], job, level, output, adjust);
        }
        if (job == 34)
        {
            // Iaijutsu follow-ups require both the matching preceding cast and a live ready state.
            uint step = last switch
            {
                25781 when c.Kaeshi == 4 => 25782,
                7487 when c.Has(ComboHighlightState.TsubameReady) => 16486,
                7488 when c.Has(ComboHighlightState.KaeshiGokenReady) => 16485,
                36965 when c.Has(ComboHighlightState.TendoGokenReady) => 36967,
                36966 when c.Has(ComboHighlightState.TendoSetsugekkaReady) => 36968,
                _ => 0
            };
            if (step != 0) return Choices([step], job, level, output, adjust);
            if (c.Has(ComboHighlightState.Meikyo))
                return Choices(c.Area ? [7484, 7485] : [7480, 7481, 7482], job, level, output, adjust);
        }
        if (job == 39)
        {
            if (c.Has(ComboHighlightState.Enshrouded))
            {
                if (c.Lemure == 0) return 0;
                if (c.Lemure == 1 && level >= 90) return Choices([24398], job, level, output, adjust);
                return Choices(c.Area ? [24397] :
                    c.Has(ComboHighlightState.EnhancedVoid) ? [24395] :
                    c.Has(ComboHighlightState.EnhancedCross) ? [24396] : [24395, 24396],
                    job, level, output, adjust);
            }
            if (c.Has(ComboHighlightState.SoulReaver) || c.Has(ComboHighlightState.Executioner))
            {
                bool execution = c.Has(ComboHighlightState.Executioner);
                return Choices(c.Area ? execution ? [36972] : [24384] :
                    c.Has(ComboHighlightState.EnhancedGibbet) ? execution ? [36970] : [24382] :
                    c.Has(ComboHighlightState.EnhancedGallows) ? execution ? [36971] : [24383] :
                    execution ? [36970, 36971] : [24382, 24383], job, level, output, adjust);
            }
        }
        if (job == 31)
        {
            if (last == 25788 && c.Has(ComboHighlightState.ExcavatorReady))
                return Choices([36981], job, level, output, adjust);
            if (c.Has(ComboHighlightState.Overheated))
                return Choices(c.Area ? [16497] : [7410], job, level, output, adjust);
        }
        if (job == 35)
        {
            if (c.ManaStacks == 3 && last is 7529 or 45962 or 37003 or 7530)
                return Choices([7525, 7526], job, level, output, adjust);
            // Actual adjusted Moulinet stage is a finite whitelist, not an arbitrary replacement hook.
            uint moulinet = last == 7530 ? 37002u : last == 37002 ? 37003u : 0;
            if (moulinet != 0 && adjust(7513) == moulinet)
                return Choices([moulinet], job, level, output, adjust);
        }
        return Fill(c.NativeAction, c.NativeActive, job, level, c.Area, output, adjust);
    }

    private int Choices(ReadOnlySpan<uint> candidates, uint job, byte level, Span<uint> output,
        Func<uint, uint> adjust)
    {
        int count = 0;
        foreach (uint id in candidates)
        {
            if (!actions.TryGetValue(id, out var info) || !info.Available(job, level)) continue;
            info = Upgrade(info, job, level);
            uint adjusted = adjust(info.Id);
            // A temporary/enchantment replacement is accepted only within the same immediate step.
            if (Canonical(adjusted) == Canonical(info.Id) && actions.TryGetValue(adjusted, out var sameStep) &&
                sameStep.Available(job, level) && (!sameStep.Player || sameStep.Level >= info.Level))
                info = sameStep;
            if (!output[..count].Contains(info.Id) && count < output.Length) output[count++] = info.Id;
        }
        return count;
    }

    private int ViperNext(in ComboChainContext c, byte level, Span<uint> output,
        Func<uint, uint> adjust, Func<uint, bool> highlighted)
    {
        if (c.Has(ComboHighlightState.Reawakened)) return 0;
        uint last = c.NativeActive ? c.NativeAction : 0;
        ReadOnlySpan<uint> candidates = last switch
        {
            34606 or 34607 => c.Has(ComboHighlightState.Flankstung | ComboHighlightState.Flanksbane) ? [34608] :
                c.Has(ComboHighlightState.Hindstung | ComboHighlightState.Hindsbane) ? [34609] : [34608, 34609],
            34608 => c.Has(ComboHighlightState.Flankstung) ? [34610] :
                c.Has(ComboHighlightState.Flanksbane) ? [34611] : [34610, 34611],
            34609 => c.Has(ComboHighlightState.Hindstung) ? [34612] :
                c.Has(ComboHighlightState.Hindsbane) ? [34613] : [34612, 34613],
            34614 or 34615 => c.Has(ComboHighlightState.Grimhunters) ? [34616] :
                c.Has(ComboHighlightState.Grimskins) ? [34617] : [34616, 34617],
            34616 or 34617 => c.Has(ComboHighlightState.Grimhunters) ? [34618] :
                c.Has(ComboHighlightState.Grimskins) ? [34619] : [34618, 34619],
            _ => c.Area ?
                c.Has(ComboHighlightState.HonedSteel) ? [34614] : c.Has(ComboHighlightState.HonedReavers) ? [34615] : [] :
                c.Has(ComboHighlightState.HonedSteel) ? [34606] : c.Has(ComboHighlightState.HonedReavers) ? [34607] : []
        };
        int count = Choices(candidates, 41, level, output, adjust);
        // Native highlights may narrow only these same-stage Viper choices, never add other ready actions.
        if (count > 1)
        {
            int lit = 0;
            for (int i = 0; i < count; i++) if (highlighted(output[i])) lit++;
            if (lit > 0 && lit < count)
            {
                int kept = 0;
                for (int i = 0; i < count; i++) if (highlighted(output[i])) output[kept++] = output[i];
                count = kept;
            }
        }

        // Display the second Viper action family above the first when both are available.
        if (count == 2)
            (output[0], output[1]) = (output[1], output[0]);

        return count;
    }
}
