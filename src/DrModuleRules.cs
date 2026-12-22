namespace WayneComboTimer;

internal enum DrModuleState { Clear, Active, Unknown, Ambiguous }

internal static class DrModuleRules
{
    internal static bool IsSource(string name) => name is "DailyRoutines" or "FuckDailyRoutines";
    internal static DrModuleState Resolve(int loaded, bool? active, bool success)
        => loaded == 0 ? DrModuleState.Clear : loaded > 1 ? DrModuleState.Ambiguous
            : !success || active is null ? DrModuleState.Unknown
            : active.Value ? DrModuleState.Active : DrModuleState.Clear;
}

// Only the verified DR build uses this translation. Never read DR settings for FDR.
internal static class DrLookup
{
    private static readonly Dictionary<string,string> Ids = new(StringComparer.Ordinal)
    {
        ["LargerColorantColoringPreviewComponent"]="m_9ebf04ea",
        ["LargerIME"]="m_c9161e09",
        ["CustomizeSightDistance"]="m_ee61c133",
        ["CustomizeGameObjectScale"]="m_2bff4b69",
        ["NoUIFade"]="m_709ff7f1",
        ["PFPageSizeCustomize"]="PFPageSizeCustomize",
        ["AutoSpeedMultiplier"]="m_56d74eba",
        ["AutoRepair"]="m_4a4d14f4",
        ["AutoTalkSkip"]="m_3bfdc4dd",
        ["AutoCutsceneSkip"]="m_166f835b",
        ["AutoFate"]="m_c0777b49",
        ["AutoCommenceDuty"]="m_6f178894",
        ["AutoShowItemNPCShopInfo"]="m_6c25d248",
        ["AutoDiscard"]="m_86514dc6",
        ["AutoMoveGearsNotInSet"]="m_ab01828d",
        ["AutoGlamourDresser"]="m_b5d7022d",
        ["LeaveDutyCommand"]="m_9847479d",
        ["FieldEntryCommand"]="m_23f455a4",
        ["OccultCrescentHelper"]="m_2776b38a",
        ["BetterMKDSupportJobList"]="m_a3f904ad",
        ["PhantomJobSwitchCommand"]="m_eb1d2b28",
        ["AutoRequestItemSubmit"]="m_e7abd129"
    };

    private static string? file;
    private static DateTime stamp;
    private static long checkedAt;
    private static readonly Dictionary<string,bool> flags = new(StringComparer.Ordinal);
    internal static bool Current { get; private set; }
    internal static void Configure(bool verified, string? path)
    {
        Current = verified;
        file = verified ? path : null;
        stamp = default;
        checkedAt = 0;
        flags.Clear();
    }

    private static bool? Read(Func<string,bool?> query, string key)
    {
        try { return query(key); }
        catch (Exception) { return null; }
    }

    internal static bool? Query(string name, Func<string,bool?> query)
    {
        if (!Current || !Ids.TryGetValue(name, out var id)) return query(name);
        var result = Read(query, name);
        if (result.HasValue) return result;
        if (id != name && Read(query, id) is bool live) return live;
        return FromFile(id, Environment.TickCount64);
    }

    internal static bool? FromFile(string id, long now)
    {
        if (file is null) return null;
        if (checkedAt == 0 || now - checkedAt >= 1000)
        {
            checkedAt = now;
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists || info.Length is <= 0 or > 8388608) throw new InvalidDataException();
                if (stamp != info.LastWriteTimeUtc)
                {
                    flags.Clear();
                    using var stream = File.OpenRead(file);
                    using var json = System.Text.Json.JsonDocument.Parse(stream);
                    var root = json.RootElement;
                    if (!root.TryGetProperty("ModuleEnabled", out var modules))
                        throw new InvalidDataException();
                    foreach (var entry in modules.EnumerateObject())
                        if (entry.Value.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
                            flags.Add(entry.Name, entry.Value.GetBoolean());
                    stamp = info.LastWriteTimeUtc;
                }
            }
            catch (Exception)
            {
                flags.Clear();
                stamp = default;
            }
        }
        return flags.TryGetValue(id, out var value) ? value : null;
    }
}
