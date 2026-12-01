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
    private bool viperArea, dancerArea;
    private int count;
    private long lastRefresh;
    private ulong lastStatusHash;
    private uint lastCombo;
    private bool lastComboActive;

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

    internal ReadOnlySpan<ComboHint> Update(IBattleChara player)
    {
        Preload();
        uint currentJob = player.ClassJob.RowId;
        bool contextChanged = actor != player.EntityId || job != currentJob || level != player.Level;
        if (contextChanged)
        { actor = player.EntityId; job = currentJob; level = player.Level; viperArea = dancerArea = false; count = 0; lastRefresh = 0; }
        var manager = ActionManager.Instance();
        if (manager == null || player.CurrentHp == 0) { count = 0; return []; }
        var combo = manager->Combo;
        bool active = float.IsFinite(combo.Timer) && combo.Timer > 0;
        if (currentJob == 41 && active && ComboHintCatalog.ViperArea(combo.Action) is { } area) viperArea = area;
        if (currentJob == 38 && active && ComboHighlightStates.DancerArea(combo.Action) is { } dncArea) dancerArea = dncArea;
        ulong hash = 1469598103934665603UL;
        var state = ComboHighlightState.None;
        foreach (var status in player.StatusList)
        {
            if (status.StatusId == 0 || !float.IsFinite(status.RemainingTime) || MathF.Abs(status.RemainingTime) <= 0) continue;
            hash = unchecked((hash ^ status.StatusId) * 1099511628211UL);
            hash = unchecked((hash ^ status.StackCount) * 1099511628211UL);
            state |= ComboHighlightStates.FromStatus(status.StatusId);
        }
        // New combo steps/status changes refresh immediately. Other resource/gauge changes are polled at 20 Hz.
        if (!contextChanged && hash == lastStatusHash && combo.Action == lastCombo && active == lastComboActive &&
            Stopwatch.GetElapsedTime(lastRefresh).TotalMilliseconds < 50) return hints.AsSpan(0, count);
        count = catalog!.FillLive(combo.Action, active, currentJob, player.Level,
            currentJob == 41 ? viperArea : dancerArea, state, ids, adjust, highlighted);
        for (int i = 0; i < count; i++)
            if (catalog.TryGet(ids[i], out var info)) hints[i] = new(info.Id, info.Icon);
        lastStatusHash = hash; lastCombo = combo.Action; lastComboActive = active; lastRefresh = Stopwatch.GetTimestamp();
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
