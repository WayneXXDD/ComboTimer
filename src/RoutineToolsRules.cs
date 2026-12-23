namespace WayneComboTimer;

public sealed class RoutineToolsSettings
{
    public AutoRepairSettings Repair { get; set; } = new();
    public AutoTalkSettings Talk { get; set; } = new();
    public AutoCutsceneSettings Cutscene { get; set; } = new();
    public PartyFinderPageSettings PartyFinder { get; set; } = new();
    public NoUiFadeSettings Fade { get; set; } = new();
    public void Normalize()
    {
        Repair ??= new(); Talk ??= new(); Cutscene ??= new(); PartyFinder ??= new(); Fade ??= new();
        Repair.RepairThreshold = float.IsFinite(Repair.RepairThreshold) ? Math.Clamp(Repair.RepairThreshold, 0, 100) : 20;
        PartyFinder.PageSize = Math.Clamp(PartyFinder.PageSize, 1, 100);
        Cutscene.WhitelistZones ??= []; Cutscene.BlacklistZones ??= [];
        Cutscene.WhitelistZones.Remove(0); Cutscene.BlacklistZones.Remove(0);
    }
    internal bool Enabled(int feature) => feature switch
    { 0 => Repair.Enabled, 1 => Talk.Enabled, 2 => Cutscene.Enabled, 3 => PartyFinder.Enabled, 4 => Fade.Enabled, _ => false };
    internal void SetEnabled(int feature, bool value)
    {
        switch (feature)
        {
            case 0: Repair.Enabled = value; break;
            case 1: Talk.Enabled = value; break;
            case 2: Cutscene.Enabled = value; break;
            case 3: PartyFinder.Enabled = value; break;
            case 4: Fade.Enabled = value; break;
        }
    }
}
public sealed class AutoRepairSettings
{
    public bool Enabled { get; set; }
    public float RepairThreshold { get; set; } = 20;
    public bool AllowNPCRepair { get; set; } = true;
    public bool PrioritizeNPCRepair { get; set; }
}
public sealed class AutoTalkSettings
{
    public bool Enabled { get; set; }
    public bool PauseWithControl { get; set; }
}
public sealed class AutoCutsceneSettings
{
    public bool Enabled { get; set; }
    public bool PauseWithControl { get; set; }
    public bool WorkMode { get; set; }
    public HashSet<uint> WhitelistZones { get; set; } = [];
    public HashSet<uint> BlacklistZones { get; set; } = [];
}
public sealed class PartyFinderPageSettings
{
    public bool Enabled { get; set; }
    public int PageSize { get; set; } = 100;
}
public sealed class NoUiFadeSettings { public bool Enabled { get; set; } }

internal static class RoutineRules
{
    internal static readonly string[] SourceModules = ["AutoRepair", "AutoTalkSkip", "AutoCutsceneSkip", "PFPageSizeCustomize", "NoUIFade"];
    internal static readonly string[] Names = ["Auto Repair", "Auto Talk Skip", "Auto Cutscene Skip", "PF Page Size", "No UI Fade"];
    internal static bool CutsceneZone(AutoCutsceneSettings settings, uint territory)
        => settings.WorkMode ? settings.WhitelistZones.Contains(territory) : !settings.BlacklistZones.Contains(territory);
    internal static int FirstIncomplete(int count, int mask)
    {
        if (count is <= 0 or > 32) return -1;
        for (int i = 0; i < count; i++) if ((mask & (1 << i)) == 0) return i;
        return -1;
    }
    internal static bool FadeAddon(string name) => name is "FadeMiddle" or "FadeBack";
    internal static bool RepairTrigger(IEnumerable<RepairGear> gear, float threshold)
        => threshold > 0 && gear.Any(item => item.ItemId != 0 && item.Condition < Math.Clamp(threshold, 0, 100) * 300f);
}

internal readonly record struct RepairGear(int Slot, uint ItemId, byte Flags, ushort Condition,
    uint RepairJob, int RequiredLevel, uint Grade);
internal readonly record struct RepairMaterial(uint Grade, uint ItemId, int Count);

internal static class RepairPlan
{
    // Reserve materials across the whole plan, including higher grades usable for lower-grade items.
    internal static IReadOnlyList<RepairGear> Self(IEnumerable<RepairGear> gear,
        IReadOnlyDictionary<uint, int> levels, IEnumerable<RepairMaterial> materials)
    {
        var available = materials.Where(m => m.Grade > 0 && m.ItemId > 0 && m.Count > 0)
            .GroupBy(m => m.Grade).ToDictionary(g => g.Key, g => g.Sum(m => m.Count));
        var plan = new List<RepairGear>();
        foreach (var item in gear.OrderBy(i => i.Condition).ThenBy(i => i.Slot))
        {
            if (item.ItemId == 0 || item.Condition >= 30000 || item.Grade == 0 || item.RepairJob == 0 ||
                !levels.TryGetValue(item.RepairJob, out int level) || level < item.RequiredLevel) continue;
            uint selected = available.Where(p => p.Key >= item.Grade && p.Value > 0).OrderBy(p => p.Key).Select(p => p.Key).FirstOrDefault();
            if (selected == 0) continue;
            available[selected]--;
            plan.Add(item);
        }
        return plan;
    }
    internal static (IReadOnlyList<RepairGear> Self, bool MaterialShortage) Analyze(
        IEnumerable<RepairGear> selected, IReadOnlyDictionary<uint,int> levels, IEnumerable<RepairMaterial> materials)
    {
        var available = materials.Where(m=>m.Grade>0 && m.ItemId>0 && m.Count>0)
            .GroupBy(m=>m.Grade).ToDictionary(g=>g.Key,g=>g.Sum(m=>m.Count));
        var result = new List<RepairGear>();
        bool shortage = false;
        foreach (var item in selected)
        {
            uint grade = available.Where(p=>p.Key>=item.Grade && p.Value>0).OrderBy(p=>p.Key).Select(p=>p.Key).FirstOrDefault();
            if (item.RepairJob != 0 && item.Grade != 0 && levels.TryGetValue(item.RepairJob,out int level) &&
                level>=item.RequiredLevel && grade != 0)
            { available[grade]--; result.Add(item); }
            else if (grade == 0) shortage=true;
        }
        return (result,shortage);
    }
    internal static bool SameEquipment(RepairGear before, RepairGear now)
        => before.Slot == now.Slot && before.ItemId == now.ItemId && before.Flags == now.Flags;
}

internal sealed class PageSizeOwnership
{
    private short? original;
    private short applied;
    internal bool TryApply(short current, int requested, out short result)
    {
        result = current;
        if (current is < 0 or > 100 || requested is < 1 or > 100) return false;
        original ??= current;
        result = applied = (short)requested;
        return true;
    }
    internal short Restore(short current) => original.HasValue && current == applied ? original.Value : current;
    internal void Clear() { original = null; applied = 0; }
}
