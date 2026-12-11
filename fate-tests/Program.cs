using System.Numerics;
using System.Text.Json;
using Dalamud.Plugin;
using WayneComboTimer;

static void Check(bool condition, string failure)
{
    if (!condition) throw new InvalidOperationException(failure);
}

var legacy = JsonSerializer.Deserialize<FateFarmSettings>("{}")!;
legacy.Normalize();
Check(!legacy.Enabled && legacy.Mode == FateFarmMode.SingleZone, "New automation must remain off for existing configs.");
Check(legacy.Commands() == ("/rotation manual", "/rotation off"), "RSR options must provide explicit start and stop.");
int[] helpers = [FeatureCategories.FateChocobo, FeatureCategories.FateGreens, FeatureCategories.FateRefuseTrade,
    FeatureCategories.FateDutyRecovery, FeatureCategories.FateInstanceSwitch, FeatureCategories.FateItemSubmit];
Check(helpers.All(id => !legacy.Support.Enabled(id)), "FATE helpers must remain off for existing configurations.");
foreach (int id in helpers)
{
    legacy.Support.Enable(id, true);
    Check(helpers.Count(legacy.Support.Enabled) == 1, "FATE helper toggles must remain independent.");
    legacy.Support.Enable(id, false);
}
Check(FateSupportRules.UseGreens(true, true, 0, 4, 3), "Summoning requires at least one greens above the reserve.");
Check(!FateSupportRules.UseGreens(false, true, 0, 4, 3), "Renew-only must never summon a new companion.");
Check(FateSupportRules.UseGreens(false, true, 300, 4, 3) &&
    !FateSupportRules.UseGreens(false, true, 301, 4, 3) &&
    !FateSupportRules.UseGreens(true, true, 0, 3, 3), "Renewal threshold or reserve boundary is incorrect.");
Check(new[] { 0, 1, 2, 3, 4 }.Select(FateSupportRules.StanceAction).SequenceEqual([0u, 4u, 6u, 7u, 5u]),
    "The UI order must map to the actual BuddyAction IDs.");
Check(FateSupportRules.ChooseInstance(3, 0, [3, 1, 2]) == 1 &&
    FateSupportRules.ChooseInstance(1, 0, [3, 1]) == 3 &&
    FateSupportRules.ChooseInstance(2, 2, [1, 2, 3]) == 0 &&
    FateSupportRules.ChooseInstance(2, 4, [1, 2, 3]) == 0, "Choose only available lines and wrap to the first.");
Check(FateSupportRules.OwnsRecoveryDuty(56, true, true) &&
    !FateSupportRules.OwnsRecoveryDuty(56, false, true) &&
    !FateSupportRules.OwnsRecoveryDuty(56, true, false) &&
    !FateSupportRules.OwnsRecoveryDuty(57, true, true), "Recover only from the designated unrestricted solo queue.");
Check(!FateSupportRules.RefuseIncomingTrade(5, 5, 10, 20) &&
    FateSupportRules.RefuseIncomingTrade(6, 5, 10, 20) &&
    !FateSupportRules.RefuseIncomingTrade(0, 5, 10, 20), "Manual outgoing trades and missing trade partners must be preserved.");
Check(!legacy.Support.SubmitHighQuality, "Automatic use of HQ inventory must be opt-in.");
for (int count = 1; count <= ItemSubmissionRules.MaxSlots; count++)
{
    var slots = new RequestSlot[count];
    for (int i = 0; i < count; i++) slots[i] = new((uint)(i / 2 + 2700), 0, 0);
    for (int i = 0; i < count; i++)
    {
        Check(ItemSubmissionRules.NextUnfilled(slots) == i, "Select only the first unfilled slot, including repeated item IDs.");
        slots[i] = slots[i] with { StagedItem = slots[i].RequiredItem, StagedQuantity = 1 };
    }
    Check(ItemSubmissionRules.NextUnfilled(slots) == -1, "Only a fully staged request may reach the handover button.");
}
RequestSlot[] wrongOrMissing = [new(10, 10, 2), new(20, 10, 2), new(30, 30, 1)];
Check(ItemSubmissionRules.NextUnfilled(wrongOrMissing) == 1, "A different staged item cannot satisfy a row.");
wrongOrMissing[1] = new(20, 20, 0);
Check(ItemSubmissionRules.NextUnfilled(wrongOrMissing) == 1, "A zero quantity is still an unfilled row.");
RequestOption[] itemOptions = [new(27, 1000027, 4, true), new(30, 30, 2, false), new(27, 27, 1, false)];
Check(ItemSubmissionRules.ChooseItem(itemOptions, 27, false, true) == 27, "Prefer normal quality for an ordinary requirement.");
Check(ItemSubmissionRules.ChooseItem(itemOptions, 27, true, true) == 1000027 &&
      ItemSubmissionRules.ChooseItem(itemOptions, 27, true, false) == 0, "HQ selection requires explicit permission.");
Check(ItemSubmissionRules.ChooseItem(itemOptions, 29, false, true) == 0, "Never pick a different item.");
Check(ItemSubmissionRules.CanConfirmHq(true, true, true) &&
    !ItemSubmissionRules.CanConfirmHq(true, true, false) &&
    !ItemSubmissionRules.CanConfirmHq(true, false, true), "Confirm only known warnings attached to our recent handover.");
Check(!FateFarmRules.ValidCommand("/ctfate start") && !FateFarmRules.ValidCommand("/rotation auto\n/echo x"),
    "Recursive and multiline commands must be rejected.");
Check(FateFarmRules.ValidCommand("/rotation manual"), "A normal chat command must remain usable.");
legacy.CombatProvider = FateCombatProvider.Wrath;
Check(legacy.Commands() == ("/wrath auto on", "/wrath auto off"), "Wrath must use explicit state rather than toggle commands.");

var visited = new Dictionary<uint, long> { [134] = 300, [135] = 100, [138] = 200 };
uint[] zones = [134, 135, 138];
Check(FateFarmRules.PickZone(FateFarmMode.SingleZone, zones, 135, false, 0, visited) == 134, "Single-zone mode switched away.");
Check(FateFarmRules.PickZone(FateFarmMode.MainSubZone, [134, 135], 134, false, 0, visited) == 135, "Main did not fall back to sub.");
Check(FateFarmRules.PickZone(FateFarmMode.MainSubZone, [134, 135], 135, true, 1, visited) == 134, "Sub completion did not return to main.");
Check(FateFarmRules.PickZone(FateFarmMode.MainSubZone, [134, 135], 135, true, 0, visited) == 135, "Sub abandoned a valid first FATE.");
Check(FateFarmRules.PickZone(FateFarmMode.MultiZone, zones, 134, false, 0, visited) == 135, "Multi did not choose least-recent zone.");
Check(FateFarmRules.PickZone(FateFarmMode.Custom, [135, 138], 134, true, 0, visited) == 135, "Custom farmed a completed zone.");
Check(FateFarmRules.PickZone(FateFarmMode.Custom, [], 134, false, 0, visited) == 0, "Custom did not stop after satisfying goals.");
Check(FateGoals.Presets.Count == 9 && FateGoals.Presets.Sum(x => x.Goals.Count) == 90, "FDR preset coverage changed.");
Check(FateGoals.Presets[3].Goals.Any(g => g is { Territory: 180, ItemId: 7858, Quantity: 1 }), "Atma territory did not match the source.");
Check(FateGoals.Presets[8].Goals.Any(g => g is { Territory: 613, ItemId: 30806, MinionId: 393 }), "Legendary medal/minion mapping did not match.");
var combined = new FateZoneGoal(134, 7856, 1, 5);
Check(!FateGoals.Reached(combined, 0, 5) && !FateGoals.Reached(combined, 1, 4) && FateGoals.Reached(combined, 1, 5),
    "A combined item and count goal must satisfy both constraints.");
Check(!FateFarmRules.IsSuccessfulCompletion(true, 100, true, false), "A nearby win must not count without contribution.");
Check(!FateFarmRules.IsSuccessfulCompletion(false, 100, true, true), "A full progress bar must not count until resolution.");
Check(FateFarmRules.IsSuccessfulCompletion(true, 100, true, true), "A participated success was not counted.");

var ipc = new FakeIpc();
var goal = new Vector3(100, 0, 100);
List<Vector3> route = [];
var oldQuery = new TaskCompletionSource<List<Vector3>>();
var newQuery = new TaskCompletionSource<List<Vector3>>();
CancellationToken first = default;
int requests = 0, stopCalls = 0;
bool simpleMoving = false;
ipc.Handlers["vnavmesh.Nav.IsReady"] = _ => true;
ipc.Handlers["vnavmesh.Query.Mesh.NearestPoint"] = args => args[0];
ipc.Handlers["vnavmesh.Nav.PathfindCancelable"] = args =>
{
    if (++requests == 1)
    {
        first = (CancellationToken)args[3]!;
        return oldQuery.Task;
    }
    return newQuery.Task;
};
ipc.Handlers["vnavmesh.Path.MoveTo"] = args => route = (List<Vector3>)args[0]!;
ipc.Handlers["vnavmesh.Path.IsRunning"] = _ => route.Count != 0;
ipc.Handlers["vnavmesh.Path.ListWaypoints"] = _ => route;
ipc.Handlers["vnavmesh.SimpleMove.PathfindInProgress"] = _ => simpleMoving;
ipc.Handlers["vnavmesh.Path.Stop"] = _ => { stopCalls++; route = []; return null; };
using var navigation = new FateNavigation(ipc);
Check(navigation.Ready(), "Original vnavmesh readiness gate was not called.");
navigation.Travel(Vector3.Zero, goal, false, 1000);
navigation.Stop();
Check(first.IsCancellationRequested, "A pending path was not cancelled.");
oldQuery.SetResult([goal]);
simpleMoving = true;
navigation.Travel(Vector3.Zero, goal, false, 3000);
Check(requests == 1 && route.Count == 0, "Stale results or another plugin's pending path were overwritten.");
simpleMoving = false;
navigation.Travel(Vector3.Zero, goal, false, 4000);
newQuery.SetResult([goal]);
navigation.Travel(Vector3.Zero, goal, false, 4300);
Check(route.SequenceEqual([goal]), "A new valid query was not handed off.");
var foreign = new Vector3(200, 0, 200);
route = [foreign];
navigation.Stop();
Check(stopCalls == 0 && route.SequenceEqual([foreign]), "A route that replaced ours was stopped.");
route = [];
navigation.Travel(Vector3.Zero, goal, false, 6000);
navigation.Travel(Vector3.Zero, goal, false, 6300);
navigation.Stop();
Check(stopCalls == 1 && route.Count == 0, "The route owned by this session was not stopped.");

string? preset = "Previous";
bool forced = false;
ipc.Handlers["BossMod.Presets.Get"] = args => Equals(args[0], "FATE") ? "{}" : null;
ipc.Handlers["BossMod.Presets.GetActive"] = _ => preset;
ipc.Handlers["BossMod.Presets.SetActive"] = args => { preset = (string?)args[0]; forced = false; return true; };
ipc.Handlers["BossMod.Presets.ClearActive"] = _ => { preset = null; return true; };
ipc.Handlers["BossMod.Presets.GetForceDisabled"] = _ => forced;
ipc.Handlers["BossMod.Presets.SetForceDisabled"] = _ => { forced = true; preset = "ForceDisabled"; return true; };
var boss = new FateBossMod(ipc);
Check(!boss.Exists("Unknown") && boss.Exists("FATE"), "BMR presets must exist before being activated.");
Check(boss.Begin("FATE") && preset == "FATE", "BMR preset did not activate.");
boss.End();
Check(preset == "Previous", "Previous BMR rotation was not restored.");
Check(boss.Begin("FATE"), "Could not re-enable BMR.");
preset = "UserOverride";
boss.End();
Check(preset == "UserOverride", "A manually selected BMR preset was overwritten.");
forced = true;
preset = "ForceDisabled";
Check(boss.Begin("FATE"), "Could not start from force-disabled BMR.");
boss.End();
Check(forced && preset == "ForceDisabled", "Previous force-disabled BMR was not restored.");

Console.WriteLine("FATE modes, vnavmesh and BMR ownership, and the six helper rules passed, including one to five hand-in slots.");
