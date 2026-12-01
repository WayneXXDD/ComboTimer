using System.Reflection;
using System.Diagnostics;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using SheetAction = Lumina.Excel.Sheets.Action;

namespace WayneComboTimer;

internal readonly record struct ComboHint(uint Action, uint Icon);

internal sealed unsafe class ComboHintTracker
{
    private ComboHintCatalog? catalog;
    private readonly IDataManager data;
    private readonly Func<uint, uint> adjust = Adjust;
    private readonly Func<uint, bool> highlighted = Highlighted;
    private readonly uint[] ids = new uint[8];
    private readonly ComboHint[] hints = new ComboHint[8];
    private uint actor;
    private uint job;
    private byte level;
    private bool area;
    private readonly ComboGcdHistory history = new();
    private uint areaRevision;
    private ComboChainContext lastContext;
    private int count;
    private long lastRefresh;
    private ulong lastStatusHash;

    internal ComboHintTracker(IDataManager data) => this.data = data;
    internal void Preload() => catalog ??= Build(data);

    private static ComboHintCatalog Build(IDataManager data)
    {
        // Stable job IDs avoid client-language-dependent ClassJob abbreviations.
        // Reflection is cached at load, never in the frame update.
        string[] names = ["ADV", "GLA", "PGL", "MRD", "LNC", "ARC", "CNJ", "THM",
            "CRP", "BSM", "ARM", "GSM", "LTW", "WVR", "ALC", "CUL", "MIN", "BTN", "FSH",
            "PLD", "MNK", "WAR", "DRG", "BRD", "WHM", "BLM", "ACN", "SMN", "SCH", "ROG",
            "NIN", "MCH", "DRK", "AST", "SAM", "RDM", "BLU", "GNB", "DNC", "RPR", "SGE", "VPR", "PCT", "BST"];
        var categories = new Dictionary<uint, ulong>();
        var jobs = names.Select((name, index) => (RowId: (uint)index,
                Property: typeof(ClassJobCategory).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)))
            .Where(j => j.Property?.PropertyType == typeof(bool)).ToArray();
        foreach (var category in data.GetExcelSheet<ClassJobCategory>())
        {
            ulong mask = 0;
            object boxed = category;
            foreach (var entry in jobs)
                if (entry.Property!.GetValue(boxed) is true) mask |= 1UL << (int)entry.RowId;
            categories[category.RowId] = mask;
        }
        var rows = new List<ComboActionData>();
        foreach (var action in data.GetExcelSheet<SheetAction>())
        {
            if (action.IsPvP || action.ClassJobLevel == 0) continue;
            categories.TryGetValue(action.ClassJobCategory.RowId, out var mask);
            rows.Add(new(action.RowId, action.ActionCombo.RowId, action.ClassJobLevel, mask, action.Icon, action.IsPlayerAction, action.IsPvP, (byte)action.ActionCategory.RowId, action.ActionProcStatus.RowId));
        }
        return new(rows);
    }

    internal ReadOnlySpan<ComboHint> Clear()
    {
        actor = job = 0; level = 0; area = false; count = 0; lastRefresh = 0;
        areaRevision = 0; lastContext = default; history.Reset();
        return [];
    }

    internal ReadOnlySpan<ComboHint> Update(IBattleChara player)
    {
        Preload();
        uint currentJob = player.ClassJob.RowId;
        bool contextChanged = actor != player.EntityId || job != currentJob || level != player.Level;
        if (contextChanged)
        {
            Clear(); actor = player.EntityId; job = currentJob; level = player.Level;
        }
        var manager = ActionManager.Instance();
        if (manager == null || player.CurrentHp == 0) return Clear();
        var combo = manager->Combo;
        bool active = float.IsFinite(combo.Timer) && combo.Timer > 0;
        double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        // Shared weaponskill/spell GCD group (zero-based 57). It is read only; no recast memory writes.
        var recast = manager->GetRecastGroupDetail(57);
        if (recast != null && catalog!.TryGet(recast->ActionId, out var gcd) &&
            gcd.Available(currentJob, player.Level) && gcd.Category is 2 or 3)
            history.Observe(gcd.Id, recast->IsActive, recast->Elapsed, recast->Total, player.IsCasting, now);
        if (history.Revision != areaRevision)
        {
            if (ComboHighlightStates.BasicArea(history.Last) is { } observedArea) area = observedArea;
            areaRevision = history.Revision;
        }
        else if (!history.Recent(now) && active && ComboHighlightStates.BasicArea(combo.Action) is { } nativeArea)
            area = nativeArea;
        ulong hash = 1469598103934665603UL;
        var state = ComboHighlightState.None;
        foreach (var status in player.StatusList)
        {
            if (status.StatusId == 0 || !float.IsFinite(status.RemainingTime) || MathF.Abs(status.RemainingTime) <= 0) continue;
            hash = unchecked((hash ^ status.StatusId) * 1099511628211UL);
            hash = unchecked((hash ^ status.Param) * 1099511628211UL);
            state |= ComboHighlightStates.FromStatus(status.StatusId);
        }
        byte gun = 0, mana = 0, lemure = 0, dance = 0, kaeshi = 0, danceIndex = 0;
        var gauge = JobGaugeManager.Instance();
        if (gauge != null && gauge->CurrentGauge != null && gauge->ClassJobId == currentJob)
        {
            switch (currentJob)
            {
                case 37: gun = gauge->Gunbreaker.AmmoComboStep; break;
                case 35: mana = gauge->RedMage.ManaStacks; break;
                case 39: lemure = gauge->Reaper.LemureShroud; break;
                case 38: dance = (byte)gauge->Dancer.CurrentStep; danceIndex = gauge->Dancer.StepIndex; break;
                case 34: kaeshi = (byte)gauge->Samurai.Kaeshi; break;
            }
        }
        var context = new ComboChainContext(combo.Action, active, history.Last, history.Recent(now),
            area, state, gun, mana, lemure, dance, kaeshi, danceIndex);
        // New chain steps, proc transitions and gauge changes refresh immediately; otherwise at most 20 Hz.
        if (!contextChanged && hash == lastStatusHash && context == lastContext &&
            Stopwatch.GetElapsedTime(lastRefresh).TotalMilliseconds < 50) return hints.AsSpan(0, count);
        count = catalog!.FillNext(context, currentJob, player.Level, ids, adjust, highlighted);
        for (int i = 0; i < count; i++)
            if (catalog.TryGet(ids[i], out var info)) hints[i] = new(info.Id, info.Icon);
        lastStatusHash = hash; lastContext = context; lastRefresh = Stopwatch.GetTimestamp();
        return hints.AsSpan(0, count);
    }

    private static bool Highlighted(uint id)
    {
        var manager = ActionManager.Instance();
        return manager != null && manager->IsActionHighlighted(ActionType.Action, id);
    }

    private static uint Adjust(uint id)
    {
        var manager = ActionManager.Instance();
        return manager == null ? id : manager->GetAdjustedActionId(id);
    }
}
