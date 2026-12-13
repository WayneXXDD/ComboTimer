using System;
using System.Collections.Generic;
using WayneComboTimer;

static void Check(uint status, float seconds, float? expected)
{
    var actual = ViperStarter.Remaining(status, seconds);
    if (actual != expected)
        throw new Exception($"Status {status}, time {seconds}: expected {expected}, got {actual}.");
}

// A refresh first appears as a negative local duration, then receives server confirmation.
// Switching between the two enhancements must keep the display populated throughout.
Check(3672, 53.2f, 53.2f);
Check(3772, -60f, 60f);
Check(3772, 59.4f, 59.4f);
Check(3672, -60f, 60f);
Check(3672, 59.4f, 59.4f);

// Reading the duration has no 60-second cutoff and accepts subsecond durations.
Check(3672, 61f, 61f);
Check(3772, 90f, 90f);
Check(3772, -90f, 90f);
Check(3672, 0.01f, 0.01f);
Check(3772, -0.01f, 0.01f);

// Missing, expired, unrelated and non-finite status readings cannot create a timer.
Check(0, 60, null);
Check(3673, -60, null);
Check(3772, 0, null);
Check(3672, -0f, null);
Check(3672, float.NaN, null);
Check(3772, float.PositiveInfinity, null);
Check(3672, float.NegativeInfinity, null);
Console.WriteLine("Passed 17 Viper refresh and duration checks.");

static void CheckCombo(uint action, byte level, bool expected)
{
    // Base-action predecessors from the current game data, plus Simple Tweaks' two exceptions.
    var nextLevels = new Dictionary<uint, byte>
    {
        [75] = 4, [78] = 26, [84] = 56, [87] = 50, [88] = 58,
        [86] = 62, [7397] = 72, [3554] = 64, [3556] = 64, [7526] = 80,
        [9] = 4, [15] = 26, [7381] = 40, [16459] = 90, [25748] = 90, [25749] = 90,
        [31] = 4, [37] = 26, [41] = 40,
        [3617] = 2, [3623] = 26, [3621] = 40, [36928] = 96, [36929] = 96,
        [16137] = 4, [16139] = 26, [16141] = 40, [16146] = 60, [16147] = 60,
        [36937] = 100, [36938] = 100,
        [2240] = 4, [2242] = 26, [2254] = 52,
        [2866] = 2, [2868] = 26,
        [7477] = 4, [7478] = 30, [7479] = 40, [7483] = 35,
        [7504] = 35, [7512] = 50, [7525] = 80, [16530] = 90, [7530] = 52, [37002] = 52,
        [15989] = 2, [15993] = 25, [24373] = 5, [24374] = 30, [24376] = 45,
        [34678] = 86, [34679] = 86, [44879] = 2, [44883] = 12
    };
    var actual = ComboActions.HasNext(action, level, nextLevels);
    if (actual != expected)
        throw new Exception($"Combo after {action}, level {level}: expected {expected}, got {actual}.");
}

// All six upgraded steps were absent from ActionCombo's predecessor column.
CheckCombo(16479, 100, true);
CheckCombo(25770, 100, true);
CheckCombo(25771, 100, true);
CheckCombo(25772, 100, true);
CheckCombo(36954, 100, true);
CheckCombo(36955, 100, true);

// Retain level-sync limits, both fourth steps and the end of each finished combo.
CheckCombo(75, 3, false);
CheckCombo(75, 4, true);
CheckCombo(84, 55, false);
CheckCombo(84, 56, true);
CheckCombo(3554, 63, false);
CheckCombo(3554, 64, true);
CheckCombo(3556, 63, false);
CheckCombo(3556, 64, true);
CheckCombo(36952, 100, false);
CheckCombo(16477, 100, false);

// Other actions keep the original table lookup and level check.
CheckCombo(7526, 79, false);
CheckCombo(7526, 80, true);
CheckCombo(0, 100, false);
// Upgraded Machinist and Samurai starters and Red Mage's enchanted sword actions.
CheckCombo(7411, 100, true);
CheckCombo(7412, 100, true);
CheckCombo(7413, 100, false);
CheckCombo(25780, 100, true);
CheckCombo(36963, 100, true);
CheckCombo(7481, 100, false);
CheckCombo(7527, 34, false);
CheckCombo(7527, 35, true);
CheckCombo(7528, 49, false);
CheckCombo(7528, 50, true);
CheckCombo(45961, 50, true);
CheckCombo(7529, 100, false);
CheckCombo(7530, 52, true);
CheckCombo(37002, 52, true);
CheckCombo(37003, 100, false);
CheckCombo(7525, 79, false);
CheckCombo(7525, 80, true);
CheckCombo(16530, 89, false);
CheckCombo(16530, 90, true);
CheckCombo(25858, 100, false);

// Class/job changes and level sync retain the next action's actual unlock level.
CheckCombo(9, 3, false);
CheckCombo(9, 4, true);
CheckCombo(15, 25, false);
CheckCombo(15, 26, true);
CheckCombo(31, 3, false);
CheckCombo(31, 4, true);
CheckCombo(87, 49, false);
CheckCombo(87, 50, true);
CheckCombo(88, 57, false);
CheckCombo(88, 58, true);
CheckCombo(2242, 25, false);
CheckCombo(2242, 26, true);
CheckCombo(3617, 1, false);
CheckCombo(3617, 2, true);
CheckCombo(3623, 25, false);
CheckCombo(3623, 26, true);
CheckCombo(7477, 3, false);
CheckCombo(7477, 4, true);
CheckCombo(7478, 29, false);
CheckCombo(7478, 30, true);
CheckCombo(7479, 39, false);
CheckCombo(7479, 40, true);
CheckCombo(7483, 34, false);
CheckCombo(7483, 35, true);

// Cover basic, area and secondary native combos across every other supported PvE job.
CheckCombo(7381, 40, true);
CheckCombo(16459, 90, true);
CheckCombo(25748, 90, true);
CheckCombo(25749, 90, true);
CheckCombo(25750, 100, false);
CheckCombo(37, 26, true);
CheckCombo(41, 40, true);
CheckCombo(45, 100, false);
CheckCombo(3621, 40, true);
CheckCombo(36928, 96, true);
CheckCombo(36929, 96, true);
CheckCombo(36930, 100, false);
CheckCombo(16137, 4, true);
CheckCombo(16139, 26, true);
CheckCombo(16141, 40, true);
CheckCombo(16146, 60, true);
CheckCombo(16147, 60, true);
CheckCombo(36937, 100, true);
CheckCombo(36938, 100, true);
CheckCombo(36939, 100, false);
CheckCombo(2240, 4, true);
CheckCombo(2254, 52, true);
CheckCombo(15989, 2, true);
CheckCombo(15993, 25, true);
CheckCombo(15994, 100, false);
CheckCombo(24373, 5, true);
CheckCombo(24374, 30, true);
CheckCombo(24376, 45, true);
CheckCombo(24377, 100, false);
CheckCombo(34678, 86, true);
CheckCombo(34679, 86, true);
CheckCombo(34680, 100, false);
CheckCombo(44879, 2, true);
CheckCombo(44883, 12, true);
CheckCombo(44885, 100, false);
Console.WriteLine("Passed 98 standard combo availability checks across all native PvE combo jobs.");

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}, got {actual}.");
}

// Newtonsoft type metadata and private backing fields must not alter migrated positions or colors.
var hp = SettingsImport.Read<EnemyHpSettings>("""
{"$type":"EnmityHp.Config, EnmityHp","OffsetX":0,"OffsetY":-4,"Size":1.2,"Color":null,"BGColor":null,
"PaddingX":2,"PaddingY":0,"FrameBorderColor":{"$type":"Vector","X":0.66,"Y":0,"Z":0,"W":1}}
""");
Equal(0, hp.OffsetX); Equal(-4, hp.OffsetY); Equal(1.2f, hp.Size);
Equal<System.Numerics.Vector4?>(null, hp.Color);
Equal(0.66f, hp.FrameBorderColor.X);
var debuffs = SettingsImport.Read<EnemyDebuffSettings>("""
{"Enabled":true,"UpdateInterval":50,"GroupX":124,"GroupY":0,"Scale":1.079,"IconWidth":18,"IconHeight":24,
"FontSize":12,"FillFromRight":true,"DurationTextColor":{"X":1,"Y":1,"Z":1,"W":1},
"DurationEdgeColor":{"X":0,"Y":0,"Z":0,"W":1}}
""");
Equal(124, debuffs.GroupX); Equal(1.079f, debuffs.Scale);
Equal(18, debuffs.IconWidth); Equal(24, debuffs.IconHeight);
Equal(12, debuffs.FontSize); Equal(50, debuffs.UpdateInterval);
Equal(System.Numerics.Vector4.One, debuffs.DurationTextColor);
var distance = SettingsImport.Read<DistanceSettings>("""
{"DistanceWidgetConfigs":{"$type":"List","$values":[
{"mTextPosition":{"X":-999,"Y":1},"TextPosition":{"$type":"Vector","X":-200,"Y":30},
"mApplicableTargetType":6,"ApplicableTargetType":6,"mFontSize":14,"DecimalPrecision":2,
"TextColor":{"X":1,"Y":0.972549,"Z":0.6901961,"W":1},"Filters":{"mShowDistanceOnPlayers":true}},
{"TextPosition":{"X":-200,"Y":30},"ApplicableTargetType":2,"FontSize":14,"DistanceIsToRing":true}
]}}
""");
Equal(2, distance.DistanceWidgetConfigs.Count);
Equal(new System.Numerics.Vector2(-200,30), distance.DistanceWidgetConfigs[0].TextPosition);
Equal(6, distance.DistanceWidgetConfigs[0].ApplicableTargetType);
Equal(2, distance.DistanceWidgetConfigs[1].ApplicableTargetType);
Equal(14, distance.DistanceWidgetConfigs[0].FontSize);
Equal(true, distance.DistanceWidgetConfigs[0].Filters.ShowDistanceOnPlayers);
Equal(0.972549f, distance.DistanceWidgetConfigs[0].TextColor.Y);
var pingConfig = SettingsImport.Read<PingSettings>("""
{"MonitorPosition":{"$type":"Vector","X":300,"Y":150},"GraphPosition":{"X":600,"Y":150},
"FontScale":17,"MonitorBgAlpha":0,"MonitorFontColor":{"X":1,"Y":1,"Z":0,"W":1},
"MonitorIsVisible":true,"DisplayMode":0,"TrackingMode":0,"PingQueueSize":20}
""");
Equal(new System.Numerics.Vector2(300,150), pingConfig.MonitorPosition);
Equal(17f, pingConfig.FontScale); Equal(0f, pingConfig.MonitorBgAlpha);
Equal(new System.Numerics.Vector4(1,1,0,1), pingConfig.MonitorFontColor);
Equal(true, pingConfig.MonitorIsVisible);
var fpsConfig = SettingsImport.Read<FpsSettings>("""{"Enable":true,"AlternativeFPSLabel":true,"HistorySnapshotCount":300}""");
Equal(true, fpsConfig.Enable); Equal(true, fpsConfig.AlternativeFPSLabel); Equal(300, fpsConfig.HistorySnapshotCount);
var roundTrip = SettingsImport.Read<DistanceSettings>(System.Text.Json.JsonSerializer.Serialize(distance, SettingsImport.JsonOptions));
Equal(distance.DistanceWidgetConfigs[0].TextColor, roundTrip.DistanceWidgetConfigs[0].TextColor);
Equal(distance.DistanceWidgetConfigs[1].TextPosition, roundTrip.DistanceWidgetConfigs[1].TextPosition);
{
    var cache = new PingWorldCache();
    int lookups = 0;
    for (int i=0; i<100000; i++)
    {
        uint id = i < 40000 ? 10u : i < 80000 ? 20u : i < 90000 ? 0u : 10u;
        uint expected = id/10;
        if (!cache.TryGet(id,out uint dc))
        {
            dc = expected;
            lookups++;
            cache.Store(id,dc);
        }
        Equal(expected,dc);
    }
    Equal(3,lookups);
    cache.Store(10,0);
    Equal(false,cache.TryGet(10,out _));
    var rng = new Random(17035);
    foreach(int size in new[]{0,1,2,30,300,3600})
    {
        var history = new Queue<float>();
        for(int i=0;i<size;i++) history.Enqueue((float)rng.NextDouble()*240f+1f);
        foreach (bool avg in new[]{true,false})
        foreach (bool min in new[]{true,false})
        {
            var values = FpsSummary.Calculate(history,avg,min);
            Equal(size>0 && avg ? history.Average() : 0f,values.Average);
            Equal(size>0 && min ? history.Min() : 0f,values.Minimum);
        }
    }
    Console.WriteLine($"Ping world trace: 100000 frames, {lookups} lookups. FPS 24 summary combinations matched.");
}
Equal<double?>(52, PingMonitor.Choose(50,52));
Equal<double?>(100, PingMonitor.Choose(100,40));
Equal<double?>(40, PingMonitor.Choose(null,40));
Equal<double?>(45, PingMonitor.Choose(45,null));
Equal<double?>(null, PingMonitor.Choose(null,null));
Equal(true, PingMonitor.IsGamePort(55021)); Equal(true, PingMonitor.IsGamePort(55551));
Equal(false, PingMonitor.IsGamePort(443)); Equal(false, PingMonitor.IsGamePort(55041));
Console.WriteLine("Passed settings migration, round-trip, ping aggregation and server-port checks.");

SettingsImport.ImportPingWindowPositions(pingConfig, """
[Window][unrelated]
Pos=987,654
[Window][###PingPluginMonitor]
Pos=-2,-5
Size=226,87
[Window][Ping history###PingPluginGraph]
Pos=640,180
[Window][ignored]
Pos=123,456
""");
Equal(new System.Numerics.Vector2(-2,-5), pingConfig.MonitorPosition);
Equal(new System.Numerics.Vector2(640,180), pingConfig.GraphPosition);
SettingsImport.ImportPingWindowPositions(pingConfig, """
[Window][###PingPluginMonitor]
Pos=NaN,4
[Window][###PingPluginGraph]
Pos=invalid,4
""");
Equal(new System.Numerics.Vector2(-2,-5), pingConfig.MonitorPosition);
Equal(new System.Numerics.Vector2(640,180), pingConfig.GraphPosition);
Console.WriteLine("Passed saved ImGui position migration and invalid-coordinate checks.");

// Forwarded or unavailable TCP endpoints must use the current data center rather than a local proxy.
var fallbackAddresses = new[] { "119.252.36.6", "119.252.36.7", "119.252.36.8",
    "204.2.29.6", "204.2.29.7", "80.239.145.6", "80.239.145.7", "204.2.29.8",
    "153.254.80.103", "119.252.36.9", "204.2.29.9", "80.239.145.8" };
for (uint i = 1; i <= fallbackAddresses.Length; i++)
    Equal(fallbackAddresses[i - 1], PingMonitor.SelectAddress(null, i)?.ToString());
Equal<System.Net.IPAddress?>(null, PingMonitor.SelectAddress(null, 0));
Equal<System.Net.IPAddress?>(null, PingMonitor.SelectAddress(null, 999));
foreach (var unusable in new[] { System.Net.IPAddress.Loopback, System.Net.IPAddress.IPv6Loopback,
    System.Net.IPAddress.Any, System.Net.IPAddress.IPv6Any })
    Equal("119.252.36.8", PingMonitor.SelectAddress(unusable, 3)?.ToString());
var worldAddress = System.Net.IPAddress.Parse("203.0.113.10");
Equal(worldAddress, PingMonitor.SelectAddress(worldAddress, 3));
Equal(worldAddress, PingMonitor.SelectAddress(worldAddress, 0));
// Moving between data centers changes the fallback, even without a visible world connection.
Equal("80.239.145.6", PingMonitor.SelectAddress(null, 6)?.ToString());

// One backend failing must not discard a successful result from the other backend.
var failed = await PingMonitor.TryMeasurement(() => Task.FromException<double?>(
    new System.Net.NetworkInformation.PingException("unavailable")), CancellationToken.None);
var synchronousFailure = await PingMonitor.TryMeasurement(
    () => throw new DllNotFoundException(), CancellationToken.None);
var successful = await PingMonitor.TryMeasurement(() => Task.FromResult<double?>(42), CancellationToken.None);
Equal<double?>(null, failed);
Equal<double?>(null, synchronousFailure);
Equal<double?>(42, PingMonitor.Choose(successful, failed));
Equal<double?>(42, PingMonitor.Choose(failed, successful));
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    bool propagated = false;
    try { await PingMonitor.TryMeasurement(() => Task.FromCanceled<double?>(cancelled.Token), cancelled.Token); }
    catch (OperationCanceledException) { propagated = true; }
    Equal(true, propagated);
}
Console.WriteLine("Passed 26 data-center fallback, independent measurement failure and cancellation checks.");


// Installed-but-disabled plugins must not suppress their replacement; loaded plugins must.
var conflictRoot = Path.Combine(Path.GetTempPath(), "wayne-combo-conflicts-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(conflictRoot);
var simplePath = Path.Combine(conflictRoot, "SimpleTweaksPlugin.json");
int configRevision = 0;
void WriteSimple(string json)
{
    File.WriteAllText(simplePath, json);
    File.SetLastWriteTimeUtc(simplePath, DateTime.UtcNow.AddSeconds(++configRevision));
}
try
{
    var guard = new SourceConflictGuard(simplePath);
    var allEnabled = Enumerable.Repeat(true, 7).ToArray();
    Equal(false, SourceConflictGuard.DisableModules(allEnabled, guard.Detect([])));
    Equal(true, allEnabled.All(v => v));
    for (int original = 1; original < SourceConflictGuard.Sources.Count; original++)
    {
        string name = SourceConflictGuard.Sources[original];
        var inactive = guard.Detect([(name, false)]);
        Equal(false, inactive.Any(v => v));
        var blocked = guard.Detect([(name, true)]);
        var enabled = Enumerable.Repeat(true, 7).ToArray();
        Equal(true, SourceConflictGuard.DisableModules(enabled, blocked));
        for (int module = 0; module < enabled.Length; module++)
            Equal(module != original, enabled[module]);
        Equal(false, SourceConflictGuard.DisableModules(enabled, blocked));
        // Resolving a conflict must not silently switch the feature back on.
        Equal(false, SourceConflictGuard.DisableModules(enabled, guard.Detect([])));
        Equal(false, enabled[original]);
    }

    WriteSimple("""{"EnabledTweaks":["UiAdjustments@TargetHP","UiAdjustments@PartyListStatusTimers"]}""");
    Equal(false, guard.Detect([("SimpleTweaksPlugin", true)])[0]);
    Equal(false, guard.SimpleStateUnknown);
    // Toggling the tweak while SimpleTweaks remains loaded must refresh its cached state.
    WriteSimple("""{"EnabledTweaks":["UiAdjustments@ComboTimer","UiAdjustments@TargetHP"]}""");
    var timerBlocked = guard.Detect([("SimpleTweaksPlugin", true)]);
    Equal(true, timerBlocked[0]);
    Equal(false, timerBlocked.Skip(1).Any(v => v));
    var modules = Enumerable.Repeat(true, 7).ToArray();
    Equal(true, SourceConflictGuard.DisableModules(modules, timerBlocked));
    Equal(false, modules[0]);
    Equal(true, modules.Skip(1).All(v => v));

    // An explicit re-import or stale configuration cannot re-enable a blocked module.
    modules[0] = true;
    Equal(true, SourceConflictGuard.DisableModules(modules, timerBlocked));
    Equal(false, modules[0]);
    WriteSimple("""{"EnabledTweaks":[]}""");
    Equal(false, guard.Detect([("SimpleTweaksPlugin", true)])[0]);
    Equal(false, SourceConflictGuard.DisableModules(modules, guard.Detect([("SimpleTweaksPlugin", true)])));
    Equal(false, modules[0]);
    modules[0] = true; // User can opt in after resolving the conflict.
    Equal(false, SourceConflictGuard.DisableModules(modules, guard.Detect([("SimpleTweaksPlugin", true)])));

    WriteSimple("""{"EnabledTweaks":{"$type":"List","$values":["UiAdjustments@ComboTimer"]}}""");
    Equal(true, guard.Detect([("SimpleTweaksPlugin", true)])[0]);
    Equal(false, guard.Detect([("SimpleTweaksPlugin", false)])[0]);
    Equal<bool?>(true, SourceConflictGuard.ParseSimpleState("""{"EnabledTweaks":["ComboTimer"]}"""));
    Equal<bool?>(false, SourceConflictGuard.ParseSimpleState("""{"EnabledTweaks":["UiAdjustments@ComboTimerPreview"]}"""));
    Equal<bool?>(null, SourceConflictGuard.ParseSimpleState("""{"EnabledTweaks":null}"""));
    Equal<bool?>(null, SourceConflictGuard.ParseSimpleState("""{"EnabledTweaks":[1]}"""));
    Equal<bool?>(null, SourceConflictGuard.ParseSimpleState("""{"other":[]}"""));
    Equal<bool?>(null, SourceConflictGuard.ParseSimpleState("not json"));

    // Unreadable/partial settings must fail safely, then recover without a plugin restart.
    WriteSimple("partial");
    Equal(true, guard.Detect([("SimpleTweaksPlugin", true)])[0]);
    Equal(true, guard.SimpleStateUnknown);
    WriteSimple("""{"EnabledTweaks":[]}""");
    Equal(false, guard.Detect([("SimpleTweaksPlugin", true)])[0]);
    Equal(false, guard.SimpleStateUnknown);
    File.Delete(simplePath);
    Equal(true, guard.Detect([("SimpleTweaksPlugin", true)])[0]);
    Equal(true, guard.SimpleStateUnknown);
    Equal(false, guard.Detect([]).Any(v => v));
    Equal(false, guard.SimpleStateUnknown);
    Equal(true, new SourceConflictGuard(null).Detect([("SimpleTweaksPlugin", true)])[0]);
}
finally
{
    if (File.Exists(simplePath)) File.Delete(simplePath);
    Directory.Delete(conflictRoot);
}
Console.WriteLine("Passed all seven source-conflict mappings, SimpleTweaks live-toggle, safe-failure and re-enable checks.");

await ImprovementsChecks.Run();

NextComboChecks.Run(args.FirstOrDefault());

NativeHighlightChecks.Run(args.FirstOrDefault());
ComboGcdHistoryChecks.Run();
SimultaneousPlacementChecks.Run();
ReplacementMetadataChecks.Run(args.Skip(1).FirstOrDefault(), args.Skip(2).FirstOrDefault());
