using System.Reflection;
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
    private readonly uint[] ids = new uint[8];
    private readonly ComboHint[] hints = new ComboHint[8];
    private uint actor;
    private uint job;
    private byte level;
    private bool viperArea;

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
            rows.Add(new(action.RowId, action.ActionCombo.RowId, action.ClassJobLevel, mask, action.Icon, action.IsPlayerAction, action.IsPvP));
        }
        return new(rows);
    }

    internal ReadOnlySpan<ComboHint> Update(IBattleChara player)
    {
        Preload();
        uint currentJob = player.ClassJob.RowId;
        if (actor != player.EntityId || job != currentJob || level != player.Level)
        { actor = player.EntityId; job = currentJob; level = player.Level; viperArea = false; }
        var manager = ActionManager.Instance();
        if (manager == null) return [];
        var combo = manager->Combo;
        bool active = float.IsFinite(combo.Timer) && combo.Timer > 0;
        if (currentJob == 41 && active && ComboHintCatalog.ViperArea(combo.Action) is { } area)
            viperArea = area;
        int count = catalog!.Fill(combo.Action, active, currentJob, player.Level, viperArea, ids, adjust);
        for (int i = 0; i < count; i++)
            if (catalog!.TryGet(ids[i], out var info)) hints[i] = new(info.Id, info.Icon);
        return hints.AsSpan(0, count);
    }

    private static uint Adjust(uint id)
    {
        var manager = ActionManager.Instance();
        return manager == null ? id : manager->GetAdjustedActionId(id);
    }
}
