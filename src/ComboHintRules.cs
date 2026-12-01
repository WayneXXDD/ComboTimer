using System.Numerics;

namespace WayneComboTimer;

internal readonly record struct ComboActionData(uint Id, uint Previous, byte Level, ulong Jobs, uint Icon,
    bool Player = true, bool PvP = false, byte Category = 0, uint ProcStatus = 0)
{
    internal bool Available(uint job, byte level) => !PvP && Level > 0 && Math.Max(Level, ActionReplacementRules.MinimumLevel(Id)) <= level &&
        job < 64 && (Jobs & (1UL << (int)job)) != 0;
}

internal sealed class ComboHintCatalog
{
    private readonly Dictionary<uint, ComboActionData> actions;
    private readonly Dictionary<uint, uint[]> next;
    private readonly Dictionary<uint, ComboActionData[]> families;
    private readonly Dictionary<uint, uint[]> liveFamilies;

    internal ComboHintCatalog(IEnumerable<ComboActionData> source)
    {
        actions = source.Where(a => !a.PvP && a.Level > 0 && a.Jobs != 0 && a.Icon != 0)
            .ToDictionary(a => a.Id);
        families = actions.Values.GroupBy(a => Canonical(a.Id))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Player).ThenByDescending(a => a.Level).ToArray());
        next = actions.Values.Where(a => a.Previous != 0).GroupBy(a => Canonical(a.Previous))
            .ToDictionary(g => g.Key, g => g.Select(a => Canonical(a.Id)).Distinct().Order().ToArray());
        liveFamilies = SupportedJobs.ToArray().ToDictionary(job => job, job => actions.Values
            .Where(a => (a.Category is 2 or 3) && (a.Player || BitOperations.PopCount(a.Jobs) <= 2) &&
                (a.Jobs & (1UL << (int)job)) != 0)
            .Select(a => a.Id).Order().ToArray());
        // Native combo exceptions also used by the original timer.
        AddEdge(3556, 36952); // Wheeling Thrust -> Drakesbane
        AddEdge(3554, 36952); // Fang and Claw -> Drakesbane
        AddEdge(7526, 16530); // Verholy -> Scorch
    }

    private void AddEdge(uint previous, uint action)
    {
        if (!actions.ContainsKey(action)) return;
        var key = Canonical(previous);
        next.TryGetValue(key, out var old);
        if (old?.Contains(action) == true) return;
        next[key] = (old ?? []).Append(action).ToArray();
    }

    internal bool TryGet(uint action, out ComboActionData value) => actions.TryGetValue(action, out value);

    internal static uint Canonical(uint action) => action switch
    {
        3539 => 21, // Royal Authority -> Rage of Halone
        16479 => 75, 25770 => 86, 25771 => 84, 25772 => 88,
        36954 => 78, 36955 => 87,
        7411 => 2866, 7412 => 2868, 7413 => 2873,
        25780 => 7483, 36963 => 7477,
        7527 or 45960 => 7504, 7528 or 45961 => 7512,
        7529 or 45962 => 7516,
        _ => action
    };

    internal int Fill(uint last, bool comboActive, uint job, byte level, bool viperArea,
        Span<uint> output, Func<uint, uint> adjust)
    {
        if (output.IsEmpty) return 0;
        if (job == 41) return FillViper(last, comboActive, level, viperArea, output);
        if (!comboActive || !next.TryGetValue(Canonical(last), out var candidates)) return 0;
        int count = 0;
        foreach (var candidate in candidates)
        {
            if (!families.TryGetValue(Canonical(candidate), out var variants)) continue;
            ComboActionData info = default;
            foreach (var variant in variants)
                if (variant.Available(job, level)) { info = variant; break; }
            if (info.Id == 0) continue;
            var adjusted = adjust(Canonical(candidate));
            // Replacement plugins may hook this API. Accept only the same upgrade/enchantment family.
            // Prefer the learned upgrade over an obsolete player-action icon; temporary enchanted variants
            // are accepted only when the game actually adjusts the base action to that variant.
            if (actions.TryGetValue(adjusted, out var replacement) && replacement.Available(job, level) &&
                Canonical(adjusted) == Canonical(candidate) &&
                (!replacement.Player || replacement.Level >= info.Level))
                info = replacement;
            if (output[..count].Contains(info.Id)) continue;
            if (count < output.Length) output[count++] = info.Id;
        }
        return count;
    }

    internal static ReadOnlySpan<uint> SupportedJobs => [1, 3, 4, 29, 19, 21, 22, 30, 31, 32, 34, 35, 37, 38, 39, 41, 43];

    // This is the runtime path. Fill() is the potential-combo graph, not evidence of a live highlight.
    internal int FillLive(uint last, bool comboActive, uint job, byte level, bool area,
        ComboHighlightState state, Span<uint> output, Func<uint, uint> adjust, Func<uint, bool> highlighted)
    {
        if (output.IsEmpty || !liveFamilies.ContainsKey(job)) return 0;
        if (job == 41)
        {
            if (state.HasFlag(ComboHighlightState.Reawakened)) return 0;
            Span<uint> possible = stackalloc uint[8];
            int potential = FillViper(last, comboActive, level, area, possible);
            int count = 0;
            bool hasHoned = (state & (ComboHighlightState.HonedSteel | ComboHighlightState.HonedReavers)) != 0;
            foreach (var action in possible[..potential])
            {
                if (hasHoned && (action is 34606 or 34614) && !state.HasFlag(ComboHighlightState.HonedSteel)) continue;
                if (hasHoned && (action is 34607 or 34615) && !state.HasFlag(ComboHighlightState.HonedReavers)) continue;
                if (highlighted(action) && count < output.Length) output[count++] = action;
            }
            return count;
        }
        if (job == 38)
        {
            // Basic-combo keys become dance steps while dancing; never show their stale proc icons.
            if (state.HasFlag(ComboHighlightState.Dancing)) return 0;
            ReadOnlySpan<uint> procs = area ? [15995, 15996] : [15991, 15992];
            int count = 0;
            foreach (uint action in procs)
                if (actions.TryGetValue(action, out var info) && info.Available(job, level) &&
                    highlighted(action) && count < output.Length) output[count++] = action;
            if (count > 0) return count; // A live green proc takes precedence over the blue basic continuation.
            Span<uint> possible = stackalloc uint[8];
            int potential = Fill(last, comboActive, job, level, area, possible, adjust);
            foreach (uint action in possible[..potential])
                if (highlighted(action) && count < output.Length) output[count++] = action;
            return count;
        }

        int result = 0;
        foreach (uint raw in liveFamilies[job])
        {
            if (!actions.TryGetValue(raw, out var selected) || !selected.Available(job, level)) continue;
            selected = Upgrade(selected, job, level);
            if (selected.Category is not (2 or 3)) continue;
            if (!highlighted(selected.Id)) continue;
            uint adjusted = adjust(selected.Id);
            if (adjusted != selected.Id && actions.TryGetValue(adjusted, out var replacement) && replacement.Available(job, level) &&
                (replacement.Category is 2 or 3) && ActionReplacementRules.Related(selected.Id, adjusted) && highlighted(adjusted))
                selected = replacement;
            if (output[..result].Contains(selected.Id)) continue;
            if (result < output.Length) output[result++] = selected.Id;
        }
        return result;
    }

    private ComboActionData Upgrade(ComboActionData source, uint job, byte level)
    {
        // Type-3 ReplaceAction edges are learned trait upgrades, not temporary ready-state guesses.
        // Bound traversal guards against corrupt/cyclic future metadata.
        for (int depth = 0; depth < 8; depth++)
        {
            var upgraded = source;
            foreach (uint id in ActionReplacementRules.Permanent(source.Id))
                if (actions.TryGetValue(id, out var next) && next.Available(job, level) && next.Level >= upgraded.Level)
                    upgraded = next;
            if (upgraded.Id == source.Id) break;
            source = upgraded;
        }
        return source;
    }

    private int FillViper(uint last, bool active, byte level, bool area, Span<uint> output)
    {
        ReadOnlySpan<uint> options = active ? last switch
        {
            34606 or 34607 => [34608, 34609],
            34608 => [34610, 34611],
            34609 => [34612, 34613],
            34614 or 34615 => [34616, 34617],
            34616 or 34617 => [34618, 34619],
            _ => area ? [34614, 34615] : [34606, 34607]
        } : area ? [34614, 34615] : [34606, 34607];
        int count = 0;
        foreach (var id in options)
            if (actions.TryGetValue(id, out var action) && action.Available(41, level) && count < output.Length)
                output[count++] = id;
        return count;
    }

    internal static bool? ViperArea(uint action) => action switch
    {
        >= 34606 and <= 34613 => false,
        >= 34614 and <= 34619 => true,
        _ => null
    };
}
