using System.Text.Json;
using WayneComboTimer;

int checks = 0;
void Check(bool value, string message)
{
    checks++;
    if (!value) throw new InvalidOperationException(message);
}
bool Near(float a, float b) => Math.Abs(a - b) < .00001f;

var defaults = new MovementSpeedSettings();
Check(!defaults.Enabled && defaults.DefaultMultiplier == 1 && defaults.CombatMultiplier == 1, "New settings must preserve native speed.");
var roundTrip = JsonSerializer.Deserialize<MovementSpeedSettings>(
    JsonSerializer.Serialize(new MovementSpeedSettings { Enabled = true, DefaultMultiplier = 1.05f, CombatMultiplier = 1.12f }))!;
Check(roundTrip.Enabled && Near(roundTrip.DefaultMultiplier, 1.05f) && Near(roundTrip.CombatMultiplier, 1.12f), "Saved switch and multiplier must survive reload.");
foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0, -1, -10 })
    Check(MovementSpeedRules.Normalize(bad) == 1, "Invalid setting must fall back to native multiplier.");
Check(MovementSpeedRules.Normalize(20) == 10, "Upper bound must be enforced.");
Check(MovementSpeedRules.Normalize(.001f) == .01f, "Lower bound must be enforced.");
defaults.DefaultMultiplier = float.NaN;
defaults.Normalize();
Check(defaults.DefaultMultiplier == 1, "Settings normalization must be usable before saving.");

foreach (float original in new[] { .01f, .5f, 1f, 1.25f, 6f, 7.8f, 12f })
foreach (float factor in new[] { .5f, 1f, 1.05f, 1.12f, 1.5f, 2f, 10f })
    Check(Near(MovementSpeedRules.Apply(original, factor), original * factor),
        "The original native result must be multiplied without repeated compounding.");
Check(MovementSpeedRules.Apply(0, 2) == 0, "Native zero must remain zero.");
Check(MovementSpeedRules.Apply(-1, 2) == -1, "Native negative sentinel must remain unchanged.");
Check(float.IsNaN(MovementSpeedRules.Apply(float.NaN, 2)), "Native NaN must pass through.");
Check(float.IsPositiveInfinity(MovementSpeedRules.Apply(float.PositiveInfinity, 2)), "Native infinity must pass through.");
Check(MovementSpeedRules.Apply(float.MaxValue, 10) == float.MaxValue, "Overflow must fall back to the original result.");

int created = 0;
FakeHook? latest = null;
var core = new MovementSpeedCore(transform =>
{
    created++;
    return latest = new FakeHook(transform);
});
core.Update(false, 1.12f, true, false);
Check(created == 0 && core.State == MovementSpeedState.Disabled, "Disabled module must not install.");
core.Update(true, 1, true, false);
Check(created == 0 && core.State == MovementSpeedState.Identity, "Identity multiplier must not need a hook.");
core.Update(true, 1.12f, false, false);
Check(created == 0 && core.State == MovementSpeedState.WaitingForPlayer, "Login transition must wait without a hook.");
core.Update(true, 1.12f, true, true);
Check(created == 0 && core.State == MovementSpeedState.Conflict, "Conflicting source must block installation.");
core.Update(true, 1.12f, true, false);
var first = latest!;
Check(created == 1 && first.Enabled && core.State == MovementSpeedState.Active, "Ready module must install once.");
Check(Near(first.InvokeOriginalResult(6), 6 * 1.12f), "Adapter input must use the multiplier.");
core.Update(true, 1.5f, true, false);
Check(created == 1 && Near(first.InvokeOriginalResult(6), 9), "Editing value must reuse the live hook.");
for (int i = 0; i < 1000; i++)
{
    core.Update(true, 1.5f, true, false);
    Check(Near(first.InvokeOriginalResult(6), 9), "Steady updates must not compound or recreate.");
}
Check(created == 1, "Steady-state updates must not create hooks.");
core.Update(true, 1.5f, true, true);
Check(first.DisableCalls == 1 && first.DisposeCalls == 1 && core.Transform(6) == 6,
    "Conflict must stop applying and release the hook.");
core.Update(true, 1.5f, true, false);
Check(created == 2 && Near(core.Transform(6), 9), "Resolved context must allow a fresh hook.");
var second = latest!;
core.Update(true, 1.5f, false, false);
Check(second.DisposeCalls == 1 && core.Transform(6) == 6, "Logout must restore native math.");
core.Update(true, 1.5f, true, false);
var third = latest!;
core.Update(true, 1, true, false);
Check(third.DisposeCalls == 1 && core.Transform(6) == 6, "Returning to x1 must remove the hook.");
core.Update(true, 1.12f, true, false);
var fourth = latest!;
core.Dispose();
core.Dispose();
core.Update(true, 2, true, false);
Check(fourth.DisposeCalls == 1 && core.Transform(6) == 6 && core.State == MovementSpeedState.Disposed,
    "Disposal must be repeatable and prevent reinstallation.");

int failedCreates = 0;
var createFailure = new MovementSpeedCore(_ =>
{
    failedCreates++;
    throw new InvalidOperationException("Simulated missing signature.");
});
createFailure.Update(true, 1.12f, true, false);
createFailure.Update(true, 1.12f, true, false);
Check(failedCreates == 1 && createFailure.State == MovementSpeedState.Faulted &&
    createFailure.LastError is not null && createFailure.Transform(6) == 6,
    "Signature failure must preserve native math and avoid retrying each frame.");
createFailure.Update(false, 1.12f, true, false);
createFailure.Update(true, 1.12f, true, false);
Check(failedCreates == 2, "Explicit off/on must permit a retry.");
createFailure.Dispose();

FakeHook? failedHook = null;
var enableFailure = new MovementSpeedCore(transform =>
    failedHook = new FakeHook(transform) { FailEnable = true });
enableFailure.Update(true, 1.12f, true, false);
Check(enableFailure.State == MovementSpeedState.Faulted && failedHook!.DisposeCalls == 1 &&
    enableFailure.Transform(6) == 6, "Failed enable must release partial construction.");
enableFailure.Dispose();

FakeHook? cleanupHook = null;
var cleanupFailure = new MovementSpeedCore(transform =>
    cleanupHook = new FakeHook(transform) { FailDisable = true, FailDispose = true });
cleanupFailure.Update(true, 1.12f, true, false);
cleanupFailure.Update(false, 1.12f, true, false);
Check(cleanupFailure.State == MovementSpeedState.Faulted && cleanupFailure.Transform(6) == 6 &&
    cleanupFailure.LastError is AggregateException,
    "Cleanup errors must preserve native math and retain both failures.");
cleanupHook!.FailDisable = cleanupHook.FailDispose = false;
cleanupFailure.Update(false, 1.12f, true, false);
Check(cleanupFailure.State == MovementSpeedState.Disabled && cleanupHook.DisposeCalls == 2,
    "Failed disposal must remain reachable for a later cleanup retry.");
cleanupFailure.Dispose();


var profile = new MovementSpeedSettings { Enabled = true, DefaultMultiplier = 1.05f, CombatMultiplier = 1.12f };
var session = new MovementSpeedSession();
Check(Near(session.Select(profile, false), 1.05f), "Out of combat must use the default profile.");
Check(Near(session.Select(profile, true), 1.12f), "Combat must use the combat profile.");
session.SetTemporary(1f);
Check(session.Select(profile, true) == 1 && session.Select(profile, false) == 1,
    "A macro requesting x1 must override both saved profiles with native speed.");
session.SetTemporary(1.5f);
Check(session.Select(profile, true) == 1.5f, "Manual override must have highest priority.");
session.Clear(); // The same operation is used by territory change, logout and explicit auto/off.
Check(Near(session.Select(profile, true), 1.12f) && Near(session.Select(profile, false), 1.05f),
    "Clearing the temporary value must restore automatic selection.");
Check(Near(profile.DefaultMultiplier, 1.05f) && Near(profile.CombatMultiplier, 1.12f),
    "Temporary commands must not overwrite persistent profile values.");
foreach (float bad in new[] { float.NaN, float.PositiveInfinity, 0f, -1f, 11f })
{
    bool rejected = false;
    try { session.SetTemporary(bad); } catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected && !session.Temporary.HasValue, "Invalid temporary values must be rejected without mutation.");
}
foreach (var pair in new (string Text, SpeedCommandKind Kind)[]
{
    ("", SpeedCommandKind.Help), ("help", SpeedCommandKind.Help), ("on", SpeedCommandKind.On),
    ("OFF", SpeedCommandKind.Off), ("toggle", SpeedCommandKind.Toggle), ("auto", SpeedCommandKind.Auto),
    ("reset", SpeedCommandKind.Auto), ("0", SpeedCommandKind.Auto), ("0.00", SpeedCommandKind.Auto),
    ("status", SpeedCommandKind.Status), ("1", SpeedCommandKind.Temporary), (" 1.10 ", SpeedCommandKind.Temporary),
    ("0.01", SpeedCommandKind.Temporary), ("10", SpeedCommandKind.Temporary),
    ("NaN", SpeedCommandKind.Invalid), ("Infinity", SpeedCommandKind.Invalid), ("1e99", SpeedCommandKind.Invalid),
    ("-1", SpeedCommandKind.Invalid), ("0.001", SpeedCommandKind.Invalid), ("10.01", SpeedCommandKind.Invalid),
    ("1,10", SpeedCommandKind.Invalid), ("1 2", SpeedCommandKind.Invalid), ("off now", SpeedCommandKind.Invalid)
})
    Check(MovementSpeedCommands.Parse(pair.Text).Kind == pair.Kind, "Command parse mismatch: " + pair.Text);
var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
try
{
    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
    Check(Near(MovementSpeedCommands.Parse("1.25").Value, 1.25f), "Macros must use invariant decimal parsing.");
    Check(MovementSpeedCommands.Parse("1,25").Kind == SpeedCommandKind.Invalid, "Locale commas must not become thousands.");
}
finally { System.Globalization.CultureInfo.CurrentCulture = previousCulture; }

Check(MovementSpeedConflicts.IsSource("DailyRoutines"), "Official DR must be recognized.");
Check(MovementSpeedConflicts.IsSource("FuckDailyRoutines"), "User FDR must be recognized.");
Check(!MovementSpeedConflicts.IsSource("OtherPlugin"), "Unrelated plugins must not block speed.");
Check(MovementSpeedConflicts.Resolve(0, null, false) == MovementSpeedSource.Clear, "No loaded source must not block.");
Check(MovementSpeedConflicts.Resolve(1, false, true) == MovementSpeedSource.Clear, "Disabled source module must not block.");
Check(MovementSpeedConflicts.Resolve(1, true, true) == MovementSpeedSource.Active, "Enabled source module must block.");
Check(MovementSpeedConflicts.Resolve(1, null, true) == MovementSpeedSource.Unknown, "Nullable unknown must not mean disabled.");
Check(MovementSpeedConflicts.Resolve(1, false, false) == MovementSpeedSource.Unknown, "Failed queries must fail closed.");
Check(MovementSpeedConflicts.Resolve(2, false, true) == MovementSpeedSource.Ambiguous, "Shared provider from two loaded sources must not be trusted.");
var categories = FeatureCategories.All;
Check(categories.Select(c => c.Name).SequenceEqual(new[] {"Combat", "UI", "System", "Automation", "Inventory", "Duty", "Occult Crescent", "Fate", "Secret"}),
    "The Fate category must be added without changing the original relative order.");
Check(categories[0].Features.SequenceEqual(new[] { 0, 7, 8 }), "Combat must contain Combo, Object Scale and Movement Speed.");
Check(categories[1].Features.SequenceEqual(new[] { 1, 2, 4, 3, 10, 11, 15, 16, 23 }), "Existing UI order and new stable UI feature IDs must be preserved.");
Check(categories[2].Features.SequenceEqual(new[] { 5, 6 }), "FPS and Ping must belong to System.");
Check(categories[3].Features.SequenceEqual(new[] { 12, 13, 14, 32, 31 }), "Automation routines must retain their existing IDs after Auto Refocus is removed.");
Check(categories.SelectMany(c => c.Features).Order().SequenceEqual(Enumerable.Range(0, FeatureCategories.Last + 1).Where(id => id != 9)),
    "Every feature must appear exactly once with original stable IDs.");


var oldSettings = JsonSerializer.Deserialize<MovementSpeedSettings>(
    "{\"Enabled\":true,\"DefaultMultiplier\":1.05,\"CombatMultiplier\":1.12}")!;
Check(oldSettings.NotifyChat && oldSettings.Enabled && Near(oldSettings.DefaultMultiplier, 1.05f),
    "An existing configuration must gain notifications without changing saved speed profiles.");
var mutedSettings = JsonSerializer.Deserialize<MovementSpeedSettings>(
    JsonSerializer.Serialize(new MovementSpeedSettings { NotifyChat = false }))!;
Check(!mutedSettings.NotifyChat, "The user's chat notification choice must survive reload.");

var feedback = new MovementSpeedFeedback();
Check(feedback.Observe(true, 1, true, false) is null, "Initial native speed must not print a message.");
Check(feedback.Observe(true, 1.1f, true, false) == new MovementSpeedChange(1, 1.1f),
    "An applied multiplier change must report the previous and new values.");
Check(feedback.Observe(true, 1.1f, true, false) is null, "Identical profile values must not repeat a message.");
Check(feedback.Observe(false, 1, true, false) is null, "Loading screens must not report intermediate native speed.");
Check(feedback.Observe(false, 1, true, false) is null, "Repeated loading frames must remain quiet.");
Check(feedback.Observe(true, 1.05f, true, false) == new MovementSpeedChange(1.1f, 1.05f),
    "A territory reset must report the final resumed profile once.");
Check(feedback.Observe(true, 1.05f, true, false) is null, "Territory resume must not repeat the notice.");
Check(feedback.Observe(true, 1.12f, false, false) is null, "Muted notifications must remain quiet.");
Check(feedback.Observe(true, 1.12f, true, false) is null, "Re-enabling chat must not replay suppressed changes.");
Check(feedback.Observe(true, 1.5f, true, true) is null, "Explicit commands must not produce a second feedback line.");
Check(feedback.Observe(true, 1.5f, true, false) is null, "Command feedback must update the automatic baseline.");
Check(feedback.Observe(true, 1, true, false) == new MovementSpeedChange(1.5f, 1),
    "Turning the feature off must report return to native speed once.");
foreach (var state in Enum.GetValues<MovementSpeedState>())
    Check(MovementSpeedFeedback.Effective(state, 1.12f) ==
        (state == MovementSpeedState.Active ? 1.12f : 1),
        "Inactive, conflicted or failed speed must never be reported as applied.");
Check(MovementSpeedFeedback.Message(new(1, 1.1f), "combat") ==
    "移速: 1.00x -> 1.10x (combat)", "Messages must show clear old/new multipliers.");
Check(MovementSpeedFeedback.Factor(1.001f) == "1.001", "Valid macro precision must not be hidden by a two-decimal display.");
Check(MovementSpeedFeedback.Message(new(1, float.BitIncrement(1f)), "macro").Contains("1.00000012"),
    "Tiny valid changes must not render as identical values.");
var feedbackCulture = System.Globalization.CultureInfo.CurrentCulture;
try
{
    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
    Check(MovementSpeedFeedback.Factor(1.1f) == "1.10", "Chat multipliers must use invariant decimals.");
}
finally { System.Globalization.CultureInfo.CurrentCulture = feedbackCulture; }


// Duty profile: temporary > duty > combat > default, with migration from two-profile settings.
var migrated = JsonSerializer.Deserialize<MovementSpeedSettings>(
    "{\"Enabled\":true,\"NotifyChat\":false,\"DefaultMultiplier\":1.15,\"CombatMultiplier\":1.05}")!;
Check(migrated.Enabled && !migrated.NotifyChat && Near(migrated.DefaultMultiplier, 1.15f) &&
    Near(migrated.CombatMultiplier, 1.05f) && migrated.DutyMultiplier == 1f,
    "A previous configuration must retain both profiles and its switch; the new duty profile starts at native speed.");
var three = new MovementSpeedSettings { Enabled = true, DefaultMultiplier = 1.2f,
    CombatMultiplier = 1.1f, DutyMultiplier = .9f };
var threeSession = new MovementSpeedSession();
foreach (var scenario in new (bool Combat, bool Duty, MovementSpeedProfile Profile, float Value)[]
{
    (false,false,MovementSpeedProfile.Default,1.2f),
    (true,false,MovementSpeedProfile.Combat,1.1f),
    (false,true,MovementSpeedProfile.Duty,.9f),
    (true,true,MovementSpeedProfile.Duty,.9f),
})
{
    Check(threeSession.Profile(scenario.Combat, scenario.Duty) == scenario.Profile &&
        Near(threeSession.Select(three, scenario.Combat, scenario.Duty), scenario.Value),
        "Context and status mode must select the same priority.");
    threeSession.SetTemporary(1.35f);
    Check(threeSession.Profile(scenario.Combat, scenario.Duty) == MovementSpeedProfile.Temporary &&
        Near(threeSession.Select(three, scenario.Combat, scenario.Duty), 1.35f),
        "A macro must override all three automatic profiles.");
    threeSession.Clear();
    Check(Near(threeSession.Select(three, scenario.Combat, scenario.Duty), scenario.Value),
        "Clearing a macro must restore the current context, including a duty in combat.");
}
threeSession.SetTemporary(1f);
Check(threeSession.Select(three,true,true) == 1f, "A native-speed macro must still override the duty profile.");
threeSession.Clear();
Check(Near(threeSession.Select(three,true,true), .9f) &&
    Near(threeSession.Select(three,true,false), 1.1f) &&
    Near(threeSession.Select(three,false,false), 1.2f),
    "Leaving a duty must immediately return to combat/default selection.");
Check(Near(three.DefaultMultiplier, 1.2f) && Near(three.CombatMultiplier, 1.1f) &&
    Near(three.DutyMultiplier, .9f), "Context changes and macros must not rewrite saved profiles.");
foreach (float bad in new[] { float.NaN, float.PositiveInfinity, 0f, -1f })
{
    var brokenDuty = new MovementSpeedSettings { DutyMultiplier = bad };
    brokenDuty.Normalize();
    Check(brokenDuty.DutyMultiplier == 1, "A malformed duty multiplier must recover to native speed.");
}
foreach (bool pvp in new[] { false, true })
foreach (bool bound in new[] { false, true })
foreach (bool content in new[] { false, true })
    Check(MovementSpeedContext.IsDuty(pvp,bound,content) == (pvp || bound || content),
        "PvP matches, duty flags or current instance content must each identify duty context.");
Check(!MovementSpeedContext.IsDuty(false,false,false),
    "Open-world combat and a PvP lobby alone must not count as an active duty.");
var savedThree = JsonSerializer.Deserialize<MovementSpeedSettings>(JsonSerializer.Serialize(three))!;
Check(Near(savedThree.DutyMultiplier,.9f) && Near(savedThree.DefaultMultiplier,1.2f) &&
    Near(savedThree.CombatMultiplier,1.1f), "All three independent multipliers must survive reload.");

var zones = JsonSerializer.Deserialize<MovementSpeedSettings>(
    """{"Enabled":false,"NotifyChat":true,"DefaultMultiplier":1.0,"CombatMultiplier":1.05,"DutyMultiplier":1.05}""")!;
zones.Normalize();
Check(!zones.Enabled && zones.NotifyChat && zones.ExcludedTerritories.Count == 0 &&
    Near(zones.DutyMultiplier,1.05f) && Near(zones.CombatMultiplier,1.05f), "Existing profile migration");
Check(!zones.AddTerritory(0) && zones.AddTerritory(1238) && !zones.AddTerritory(1238) &&
    zones.AddTerritory(1363), "Reject zero and duplicate territories");
zones = JsonSerializer.Deserialize<MovementSpeedSettings>(JsonSerializer.Serialize(zones))!;
zones.Normalize();
Check(zones.Excludes(1238) && zones.Excludes(1363) && !zones.Excludes(999), "Reload territory list");
var zoneSession = new MovementSpeedSession();
FakeHook? zoneHook = null;
int hookCount = 0;
using (var zoneCore = new MovementSpeedCore(f => { hookCount++; return zoneHook = new FakeHook(f); }))
{
    foreach (float value in new[] { .75f, 1.25f })
    foreach (bool combatFlag in new[] { false, true })
    foreach (bool dutyFlag in new[] { false, true })
    {
        zones.DefaultMultiplier = value;
        zones.CombatMultiplier = value + .01f;
        zones.DutyMultiplier = value + .02f;
        float original = dutyFlag ? zones.DutyMultiplier : combatFlag ? zones.CombatMultiplier : value;
        float Selected(uint id)
        {
            if (id != 0 && zoneSession.Territory != id)
            {
                zoneSession.RequestZone(id);
                zoneSession.ConsumeZone(zones);
            }
            return zoneSession.SelectForZone(zones, combatFlag, dutyFlag, id != 0);
        }
        Check(Near(Selected(999), original), "Unlisted profile selection");
        zoneCore.Update(true, Selected(999), true, false);
        var previous = zoneHook!;
        Check(Near(previous.InvokeOriginalResult(6), original*6), "Ordinary zone");
        zoneSession.SetTemporary(value);
        Check(Selected(0) == 1 && zoneSession.Temporary == value, "Brief loading retains override without applying");
        int countBefore = hookCount;
        foreach (uint id in new uint[] { 1238, 1363 })
        {
            zoneSession.SetTemporary(value);
            zoneCore.Update(true, Selected(id), true, false);
            Check(zoneSession.Excluded && zoneSession.Temporary is null && Selected(id) == 1 &&
                zoneCore.State == MovementSpeedState.Identity && hookCount == countBefore &&
                previous.InvokeOriginalResult(6)==6 && !previous.Enabled, "Excluded zone ignores all overrides");
        }
        Check(Near(Selected(999), original), "Leaving an exclusion restores the saved profile");
        zones.AddTerritory(999);
        zoneSession.RefreshExclusions(zones);
        Check(Selected(999) == 1, "Add current territory");
        zones.ExcludedTerritories.Remove(999);
        zoneSession.RefreshExclusions(zones);
        Check(Near(Selected(999), original), "Remove current territory");
    }
}
var eventSpeed = new MovementSpeedSession();
Check(eventSpeed.ConsumeZone(zones) && eventSpeed.NeedsZone, "Load starts unresolved");
eventSpeed.Bind(zones, 0);
Check(eventSpeed.NeedsZone, "No player yet");
eventSpeed.Bind(zones, 999);
eventSpeed.SetTemporary(1.10f);
Check(!eventSpeed.SelectForZone(zones, true, true, false).Equals(1.10f) &&
    eventSpeed.Temporary.HasValue, "Transient load suspends without clearing");
Check(Near(eventSpeed.SelectForZone(zones, false, false, true),1.10f), "Resume same zone");
eventSpeed.RequestZone(999);
eventSpeed.RequestZone(1238);
Check(eventSpeed.Pending && eventSpeed.ConsumeZone(zones) && eventSpeed.Territory == 1238 &&
    eventSpeed.Excluded && eventSpeed.Temporary == null, "Latest rapid event wins");
eventSpeed.RequestZone(1238);
Check(eventSpeed.ConsumeZone(zones) && eventSpeed.Excluded, "Repeated zone is safe");
eventSpeed.RequestZone(0);
Check(eventSpeed.ConsumeZone(zones) && eventSpeed.NeedsZone && !eventSpeed.Excluded, "Logout forgets prior zone");
eventSpeed.Bind(zones,999);
eventSpeed.SetTemporary(1.10f);
zones.AddTerritory(999);
eventSpeed.RefreshExclusions(zones);
Check(eventSpeed.Excluded && eventSpeed.Temporary == null, "Editing current area clears temporary");
zones.ExcludedTerritories.Remove(999);
eventSpeed.RefreshExclusions(zones);
Check(!eventSpeed.Excluded && Near(eventSpeed.SelectForZone(zones, true,true,true), zones.DutyMultiplier),
    "Removal resumes saved setting");
eventSpeed.SetTemporary(1.10f);
zones.AddTerritory(555);
eventSpeed.RefreshExclusions(zones);
Check(Near(eventSpeed.SelectForZone(zones,false,false,true),1.10f), "Unrelated edit preserves macro");
eventSpeed.RequestZone(999);
eventSpeed.ConsumeZone(zones);
Check(!eventSpeed.Temporary.HasValue, "Territory event even with same ID clears macro");
int resolutions = 0, eventsSeen = 0;
var simulation = new MovementSpeedSession();
for (int frame=0;frame<100000;frame++)
{
    if (frame==30000) simulation.RequestZone(1238);
    if (frame==60000) simulation.RequestZone(999);
    if (simulation.ConsumeZone(zones)) eventsSeen++;
    if (simulation.NeedsZone) { resolutions++; simulation.Bind(zones,999); }
    bool combatNow = frame % 2 == 0, dutyNow = frame % 3 == 0;
    float reference = frame is >=30000 and <60000 ? 1f :
        dutyNow ? zones.DutyMultiplier : combatNow ? zones.CombatMultiplier : zones.DefaultMultiplier;
    if (!Near(simulation.SelectForZone(zones,combatNow,dutyNow,true),reference))
        throw new Exception("Zone trace differs at frame " + frame);
}
Check(eventsSeen==3 && resolutions==1, "100k frames, one bootstrap and two zone events");
Console.WriteLine($"Zone trace: 100000 frames; {eventsSeen} updates, {resolutions} ID lookup, 0 output differences.");
var malformedZones = JsonSerializer.Deserialize<MovementSpeedSettings>("""{"ExcludedTerritories":null}""")!;
malformedZones.Normalize();
Check(!malformedZones.Excludes(1238), "Null exclusion list repaired");

Console.WriteLine($"PASS: {checks} movement speed profile, macro, lifecycle, category and feedback checks.");
Console.WriteLine("The delegate matches statically inspected FDR source. API 15 compilation checks managed references; native runtime validation still requires the game.");

internal sealed class FakeHook(Func<float, float> transform) : IMovementSpeedHook
{
    internal bool Enabled { get; private set; }
    internal bool FailEnable { get; set; }
    internal bool FailDisable { get; set; }
    internal bool FailDispose { get; set; }
    internal int DisableCalls { get; private set; }
    internal int DisposeCalls { get; private set; }
    internal float InvokeOriginalResult(float original) => transform(original);
    public void Enable()
    {
        if (FailEnable) throw new InvalidOperationException("Simulated enable failure.");
        Enabled = true;
    }
    public void Disable()
    {
        DisableCalls++;
        if (FailDisable) throw new InvalidOperationException("Simulated disable failure.");
        Enabled = false;
    }
    public void Dispose()
    {
        DisposeCalls++;
        if (FailDispose) throw new InvalidOperationException("Simulated dispose failure.");
        Enabled = false;
    }
}
