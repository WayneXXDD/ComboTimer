namespace WayneComboTimer;

public enum FateFarmMode { SingleZone, MainSubZone, MultiZone, Custom }
public enum FateCombatProvider { RotationSolver, Wrath, Custom, BossMod }

public sealed class FateFarmSettings
{
    public bool Enabled { get; set; }
    public FateFarmMode Mode { get; set; }
    public FateCombatProvider CombatProvider { get; set; }
    public uint SingleZone { get; set; }
    public uint MainZone { get; set; }
    public uint SubZone { get; set; }
    public List<uint> Zones { get; set; } = [];
    public int Preset { get; set; }
    public List<FateZoneGoal> Goals { get; set; } = [];
    public List<uint> ExcludedFates { get; set; } = [];
    public string AttackStart { get; set; } = "";
    public string AttackStop { get; set; } = "";
    public string BossModPreset { get; set; } = "";
    public bool LevelSync { get; set; } = true;
    public bool StartNpcFates { get; set; } = true;
    public bool CollectFateItems { get; set; } = true;
    public bool PreferBonus { get; set; } = true;
    public bool MountForTravel { get; set; } = true;
    public FateSupportSettings Support { get; set; } = new();
    public float AttackRange { get; set; } = 3;

    internal void Normalize()
    {
        Support ??= new();
        Support.Normalize();
        if (!Enum.IsDefined(Mode)) Mode = FateFarmMode.SingleZone;
        if (!Enum.IsDefined(CombatProvider)) CombatProvider = FateCombatProvider.RotationSolver;
        Zones = (Zones ?? []).Where(id => id != 0).Distinct().ToList();
        ExcludedFates = (ExcludedFates ?? []).Where(id => id != 0).Distinct().ToList();
        Goals = (Goals ?? []).Where(goal => goal is not null && goal.IsValid).ToList();
        Preset = Math.Clamp(Preset, 0, FateGoals.Presets.Count);
        AttackStart ??= "";
        AttackStop ??= "";
        BossModPreset ??= "";
        AttackRange = float.IsFinite(AttackRange) ? Math.Clamp(AttackRange, 2, 25) : 3;
    }

    internal (string Start, string Stop) Commands() => CombatProvider switch
    {
        // RSR Manual uses the selected target while still executing the rotation.
        FateCombatProvider.RotationSolver => ("/rotation manual", "/rotation off"),
        FateCombatProvider.Wrath => ("/wrath auto on", "/wrath auto off"),
        _ => (AttackStart.Trim(), AttackStop.Trim()),
    };
}

public sealed record FateZoneGoal(uint Territory, uint ItemId, uint Quantity, uint Completions = 0, uint MinionId = 0)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Territory != 0 && (Completions != 0 || (ItemId != 0 && Quantity != 0));
}

internal static class FateGoals
{
    private static readonly uint[] Dawntrail = [1187, 1188, 1189, 1190, 1191, 1192];
    private static readonly uint[] Arr = [134, 135, 138, 139, 180, 148, 152, 154, 140, 141, 145, 146];
    private static readonly uint[] Heavensward = [397, 398, 399, 400, 401, 402];
    private static readonly uint[] Stormblood = [612, 613, 614, 620, 621, 622];
    internal sealed record Preset(string Name, IReadOnlyList<FateZoneGoal> Goals);
    internal static IReadOnlyList<Preset> Presets { get; } =
    [
        new("Demiatma（亞特瑪）", Dawntrail.Select((zone, index) => new FateZoneGoal(zone, (uint)(47744 + index), 3)).ToArray()),
        new("Crystal Paste", Dawntrail.Select(zone => new FateZoneGoal(zone, 50059, 1200)).ToArray()),
        new("Dawntrail：每區完成 5 場", Dawntrail.Select(zone => new FateZoneGoal(zone, 0, 0, 5)).ToArray()),
        new("Atma（魂晶）", Pair(Arr, [7856, 7859, 7862, 7853, 7858, 7851, 7854, 7860, 7857, 7861, 7855, 7852], 1)),
        new("Luminous Crystals（發光水晶）", Pair(Heavensward, [13569, 13572, 13574, 13573, 13570, 13571], 1)),
        new("Memories of the Dying", Pair(Heavensward, [31573, 31574, 31575, 31574, 31573, 31575], 20)),
        new("Haunting／Vexatious Memories", Pair(Stormblood, [32957, 32958, 32958, 32957, 32957, 32958], 18)),
        new("Yo-kai Watch Medals", Arr.Append(153u).Concat(Heavensward).Concat(Stormblood)
            .Select(zone => new FateZoneGoal(zone, 15167, 50)).ToArray()),
        new("Legendary Yo-kai Watch Medals",
        [
            new(148, 15168, 10, MinionId: 200), new(152, 15169, 10, MinionId: 201),
            new(153, 15170, 10, MinionId: 202), new(154, 15171, 10, MinionId: 203),
            new(140, 15172, 10, MinionId: 204), new(141, 15173, 10, MinionId: 205),
            new(145, 15174, 10, MinionId: 206), new(146, 15175, 10, MinionId: 207),
            new(134, 15176, 10, MinionId: 208), new(135, 15177, 10, MinionId: 209),
            new(138, 15178, 10, MinionId: 210), new(139, 15179, 10, MinionId: 211),
            new(180, 15180, 10, MinionId: 212), new(612, 30805, 10, MinionId: 390),
            new(397, 30804, 10, MinionId: 391), new(613, 30806, 10, MinionId: 393),
            new(398, 30803, 10, MinionId: 392),
        ]),
    ];

    private static FateZoneGoal[] Pair(uint[] territories, uint[] items, uint count)
        => territories.Zip(items, (zone, item) => new FateZoneGoal(zone, item, count)).ToArray();

    internal static bool Reached(FateZoneGoal goal, uint inventory, int completions)
        => (goal.Completions == 0 || completions >= goal.Completions)
            && (goal.ItemId == 0 || inventory >= goal.Quantity);
}

internal static class FateFarmRules
{
    internal static uint PickZone(FateFarmMode mode, IReadOnlyList<uint> eligible, uint current,
        bool anyFate, int subCompletions, IReadOnlyDictionary<uint, long> lastVisited)
    {
        if (eligible.Count == 0) return 0;
        if (mode == FateFarmMode.SingleZone) return eligible[0];
        if (mode == FateFarmMode.MainSubZone && eligible.Count == 2)
        {
            uint main = eligible[0], sub = eligible[1];
            return current == main ? (anyFate ? main : sub)
                : current == sub && subCompletions == 0 && anyFate ? sub : main;
        }
        if (anyFate && eligible.Contains(current)) return current;
        uint destination = 0;
        long oldest = long.MaxValue;
        foreach (uint zone in eligible)
        {
            if (zone == current) continue;
            var visited = lastVisited.GetValueOrDefault(zone);
            if (visited >= oldest) continue;
            oldest = visited;
            destination = zone;
        }
        return destination != 0 ? destination : eligible[0];
    }

    internal static bool ValidCommand(string value) =>
        value.Length is > 1 and <= 240 && value[0] == '/' && value[1] != '/'
        && !value.Any(char.IsControl)
        && !value.Split(' ', 2)[0].Equals("/ctfate", StringComparison.OrdinalIgnoreCase);

    internal static bool IsSuccessfulCompletion(bool resolving, int progress, bool participated, bool contributed) =>
        resolving && progress >= 100 && participated && contributed;
}
