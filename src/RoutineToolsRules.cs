using System.Text.Json;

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
    public bool ImportComplete { get; set; }
    public string ImportMessage { get; set; } = "";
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
    public bool ImportComplete { get; set; }
    public string ImportMessage { get; set; } = "";
}
public sealed class PartyFinderPageSettings
{
    public bool Enabled { get; set; }
    public int PageSize { get; set; } = 100;
    public bool ImportComplete { get; set; }
    public string ImportMessage { get; set; } = "";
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

internal sealed class RoutineCooldown
{
    private long next;
    internal bool Take(long now, int interval)
    {
        if (now < next) return false;
        next = now + Math.Max(interval, 1);
        return true;
    }
    internal void Reset() => next = 0;
}

internal sealed class PageSizeOwnership
{
    private short? original;
    private short applied;
    internal bool TryApply(short current, int requested, out short result)
    {
        result = current;
        if (current is < 1 or > 100 || requested is < 1 or > 100) return false;
        original ??= current;
        result = applied = (short)requested;
        return true;
    }
    internal short Restore(short current) => original.HasValue && current == applied ? original.Value : current;
    internal void Clear() { original = null; applied = 0; }
}

internal static class RoutineImport
{
    internal static bool ReadOnce(RoutineToolsSettings settings, string? configRoot)
    {
        bool changed = false;
        if (!settings.Repair.ImportComplete)
        {
            settings.Repair.ImportComplete = true; changed = true;
            var s = settings.Repair;
            s.ImportMessage = "未找到可用的 DR / FDR 修理設定，保留目前值。";
            if (s.RepairThreshold == 20 && s.AllowNPCRepair && !s.PrioritizeNPCRepair &&
                Unique(configRoot, "AutoRepair", out var root))
                ImportRepair(s, root);
        }
        if (!settings.Cutscene.ImportComplete)
        {
            settings.Cutscene.ImportComplete = true; changed = true;
            var s = settings.Cutscene;
            s.ImportMessage = "未找到可用的 DR / FDR 過場區域設定，保留目前值。";
            if (!s.WorkMode && s.BlacklistZones.Count == 0 && s.WhitelistZones.Count == 0 &&
                Unique(configRoot, "AutoCutsceneSkip", out var root))
                ImportCutscene(s, root);
        }
        if (!settings.PartyFinder.ImportComplete)
        {
            settings.PartyFinder.ImportComplete = true; changed = true;
            var s = settings.PartyFinder;
            s.ImportMessage = "未找到可用的 DR / FDR 招募頁數設定，保留目前值。";
            if (s.PageSize == 100 && Unique(configRoot, "PFPageSizeCustomize", out var root))
                ImportPage(s, root);
        }
        return changed;
    }
    private static bool Unique(string? configRoot, string name, out JsonElement result)
    {
        result = default;
        if (configRoot is null) return false;
        var values = new List<JsonElement>();
        foreach (string source in new[] { "DailyRoutines", "FuckDailyRoutines" })
        {
            try
            {
                string directory = Path.Combine(configRoot, source);
                string file = Path.Combine(directory, name + ".json");
                if (!File.Exists(file) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > 262144) continue;
                using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
                { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 32 });
                if (document.RootElement.ValueKind == JsonValueKind.Object) values.Add(document.RootElement.Clone());
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException) { }
        }
        if (values.Count == 0) return false;
        // Two source configs must agree on relevant settings, not private serializer metadata.
        string Signature(JsonElement value) => name switch
        {
            "AutoRepair" => string.Join("|", Raw(value, "RepairThreshold"), Raw(value, "AllowNPCRepair"), Raw(value, "PrioritizeNPCRepair")),
            "AutoCutsceneSkip" => string.Join("|", Raw(value, "WorkMode"), string.Join(",", Zones(value, "WhitelistZones").Order()), string.Join(",", Zones(value, "BlacklistZones").Order())),
            _ => Raw(value, "PageSize"),
        };
        if (values.Select(Signature).Distinct(StringComparer.Ordinal).Count() != 1) return false;
        result = values[0]; return true;
    }
    private static string Raw(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetRawText() : "";
    internal static bool ImportRepair(AutoRepairSettings settings, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("RepairThreshold", out var threshold) || threshold.ValueKind != JsonValueKind.Number || !threshold.TryGetSingle(out float value) ||
            !float.IsFinite(value) || value < 0 || value > 100) return false;
        bool allow = true, prioritize = false;
        if (root.TryGetProperty("AllowNPCRepair", out var a))
        { if (a.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false; allow = a.GetBoolean(); }
        if (root.TryGetProperty("PrioritizeNPCRepair", out var p))
        { if (p.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false; prioritize = p.GetBoolean(); }
        settings.RepairThreshold = value; settings.AllowNPCRepair = allow; settings.PrioritizeNPCRepair = prioritize;
        settings.ImportMessage = "已沿用 DR / FDR 的耐久度門檻與 NPC 修理選項；功能開關保持原狀。";
        return true;
    }
    internal static bool ImportPage(PartyFinderPageSettings settings, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("PageSize", out var page) ||
            page.ValueKind != JsonValueKind.Number || !page.TryGetInt32(out int size) || size is < 1 or > 100) return false;
        settings.PageSize = size; settings.ImportMessage = "已沿用 DR / FDR 的單頁招募數量；功能開關保持原狀。"; return true;
    }
    internal static bool ImportCutscene(AutoCutsceneSettings settings, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("WorkMode", out var mode) ||
            mode.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !TryZones(root, "WhitelistZones", out var whitelist) ||
            !TryZones(root, "BlacklistZones", out var blacklist)) return false;
        settings.WorkMode = mode.GetBoolean(); settings.WhitelistZones = whitelist;
        settings.BlacklistZones = blacklist;
        settings.ImportMessage = "已沿用 DR / FDR 的區域名單與模式；功能開關保持原狀。"; return true;
    }
    private static HashSet<uint> Zones(JsonElement root, string name)
        => TryZones(root, name, out var result) ? result : [];
    private static bool TryZones(JsonElement root, string name, out HashSet<uint> result)
    {
        result = [];
        if (!root.TryGetProperty(name, out var value)) return false;
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$values", out var nested)) value = nested;
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 4096) return false;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetUInt32(out uint id)) return false;
            if (id != 0) result.Add(id);
        }
        return true;
    }
}
