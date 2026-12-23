using System.Numerics;
using System.Text.Json;
using WayneComboTimer;

int checks = 0;
void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
var subject = new ScaleSubject("Test enemy", 123, 456, 789, 50);
foreach (var (kind, value) in new[] {
    (ObjectScaleMatch.Name, "Test enemy"), (ObjectScaleMatch.DataId, "123"),
    (ObjectScaleMatch.ObjectId, "456"), (ObjectScaleMatch.ModelCharaId, "789"),
    (ObjectScaleMatch.ModelSkeletonId, "50"), (ObjectScaleMatch.DataId, "0x7b") })
{
    var rule = CompiledScaleRule.Compile(new() { Match = kind, Value = value, Scale = .5f })!;
    Check(rule.Matches(subject), "Each supported identifier matches the intended subject.");
    Check(!rule.Matches(new("Other enemy", 124, 457, 790, 51)), "Identifiers cannot match an unrelated subject.");
}
foreach (var text in new[] { "", " ", "-1", "NaN", "0", "4294967296", "0xnotanid" })
    Check(CompiledScaleRule.Compile(new() { Value = text }) is null, "Invalid Data IDs cannot affect an object.");
Check(CompiledScaleRule.Compile(new() { Match = (ObjectScaleMatch)999, Value = "1" }) is null, "Unknown match mode is rejected.");
Check(CompiledScaleRule.Compile(new() { Value = "123", Enabled = false }) is null, "Disabled rules never match.");
var ordered = new[] {
    CompiledScaleRule.Compile(new() { Value = "123", Scale = .5f })!,
    CompiledScaleRule.Compile(new() { Value = "123", Scale = .25f })! };
Check(ordered.First(r => r.Matches(subject)).Scale == .5f, "First matching rule has priority.");
var follow = ordered[0];
foreach (float ground in new[] { -100f, 0f, 10f, 300f })
{
    Check(ObjectScaleMath.NameplateY(ground, ground + 20, follow) == ground + 10, "Half-size nameplate height follows at every altitude.");
    Check(ObjectScaleMath.NameplateY(ground, ground + 20, follow with { Scale = 2 }) == ground + 40, "Enlargement raises the nameplate.");
    Check(ObjectScaleMath.NameplateY(ground, ground + 20, follow with { FollowNameplate = false }) == ground + 20, "Disabling following restores native relative height.");
    Check(ObjectScaleMath.NameplateY(ground, ground + 20, follow with { NameplateOffsetY = -2 }) == ground + 8, "Independent negative offset lowers the bar.");
}
Check(float.IsNaN(ObjectScaleMath.NameplateY(0, float.NaN, follow)), "Invalid native positions are not replaced with invented coordinates.");
foreach (float factor in new[] { .05f, .25f, .5f, 1f, 2f, 5f })
{
    var lease = new RenderScaleLease();
    var natural = new Vector3(2, 3, 4);
    for (int i = 0; i < 100; i++)
    {
        var applied = lease.Apply(natural, factor);
        Check(applied == natural * factor, "Repeated updates never compound a multiplier.");
        Check(lease.Restore(applied, out var restored) && restored == natural, "Disable/update restores exactly the captured original transform.");
    }
    var value = lease.Apply(natural, factor);
    Check(!lease.Restore(value + Vector3.One, out _), "An external owner's transform is never overwritten during restoration.");
    Check(!lease.Restore(value, out _), "A released lease cannot restore a stale transform.");
}
var overflow = new RenderScaleLease();
var huge = new Vector3(float.MaxValue);
Check(overflow.Apply(huge, 5) == huge, "Overflow cannot write an infinite transform.");
Check(overflow.Restore(huge, out var originalHuge) && originalHuge == huge, "Overflow fallback keeps restoration ownership correct.");
var depth = new RenderScaleLease();
Check(depth.BeginUpdate() && depth.Updating, "Outer update owns scaling.");
Check(!depth.BeginUpdate(), "A base-class update nested inside an override does not scale a second time.");
Check(!depth.EndUpdate() && depth.Updating, "Returning from the base method keeps the outer scope active.");
Check(depth.EndUpdate() && !depth.Updating, "Only the outer return reapplies scaling.");
var legacy = JsonSerializer.Deserialize<ObjectScaleSettings>("{}")!;
Check(!legacy.Enabled && legacy.Rules.Count == 0, "Existing configurations keep Object Scale disabled.");
var settings = new ObjectScaleSettings { Enabled = true, Rules = [
    new() { Value = "123", Scale = float.NaN, NameplateOffsetY = float.PositiveInfinity },
    new() { Match = (ObjectScaleMatch)777, Value = "Test enemy", Scale = -100, NameplateOffsetY = 999 }
] };
settings.Normalize();
Check(settings.Enabled && settings.Rules[0].Scale == 1 && settings.Rules[0].NameplateOffsetY == 0, "Corrupt floats are repaired without changing the saved switch.");
Check(settings.Rules[1].Scale == .05f && settings.Rules[1].NameplateOffsetY == 20 && settings.Rules[1].Match == ObjectScaleMatch.Name, "Ranges and enum values are normalized.");
string snapshot = JsonSerializer.Serialize(settings);
var restoredSettings = JsonSerializer.Deserialize<ObjectScaleSettings>(snapshot)!;
Check(restoredSettings.Enabled && restoredSettings.Rules.Count == 2 && restoredSettings.Rules[1].NameplateOffsetY == 20, "Rules and independent height controls survive serialization.");
var immutable = settings.Snapshot;
settings.Rules[0].Value = "999";
Check(immutable[0].Matches(subject), "UI edits cannot mutate an already published runtime snapshot.");
settings.Touch();
Check(!settings.Snapshot[0].Matches(subject) && immutable[0].Matches(subject), "Publishing replaces a snapshot instead of changing one being read.");
Check(!snapshot.Contains("Revision"), "Runtime revision is not persisted.");

foreach (float factor in new[] { .05f, .25f, .4f, 1f, 2f, 5f })
foreach (bool model in new[] { false, true })
foreach (bool vfx in new[] { false, true })
{
    var lease = new LegacyDrScaleLease();
    var natural = new LegacyScaleValues(1.2f, 1.7f, .9f, 10);
    var observed = natural;
    var rule = follow with { Scale = factor, ScaleVfx = vfx,
        Match = model ? ObjectScaleMatch.ModelCharaId : ObjectScaleMatch.DataId };
    for (int frame = 0; frame < 100; frame++)
    {
        var change = lease.Apply(observed, rule);
        Check(MathF.Abs(change.Values.Scale - natural.Scale * factor) < .00001f, "Legacy multiplier never compounds after redraw/update.");
        Check(change.Values.Radius == natural.Radius, "Legacy mode retains original hitbox radius.");
        if (frame > 0) Check(!change.RebuildModel, "An unchanged actor is not redrawn every frame.");
        observed = change.Values with { Radius = 30 }; // Simulate native derived radius update.
    }
    observed = lease.Apply(observed, rule).Values;
    var restored = lease.Restore(observed, true).Values;
    Check(restored == natural, "Owned logical/model/VFX/radius state returns to the captured original.");
}
var externalLease = new LegacyDrScaleLease();
var originalLegacy = new LegacyScaleValues(1, 1, 1, 5);
var ownedLegacy = externalLease.Apply(originalLegacy, follow).Values;
var foreign = ownedLegacy with { Scale = 9, ModelScale = 8, VfxScale = 7, Radius = 6 };
Check(externalLease.Restore(foreign, true).Values == foreign, "Restoration never overwrites another owner's values.");
var derivedRadiusLease = new LegacyDrScaleLease();
var derivedRadiusState = derivedRadiusLease.Apply(originalLegacy, follow).Values;
Check(derivedRadiusLease.Restore(derivedRadiusState with { Radius = 99 }, true).Values.Radius == 5,
    "Restoring an owned scale also repairs its derived radius after a native redraw.");
var resetLease = new LegacyDrScaleLease();
var ownedReset = resetLease.Apply(originalLegacy, follow).Values;
var reset = resetLease.Apply(ownedReset with { Scale = 2, Radius = 99 }, follow);
Check(reset.Values.Scale == 1 && reset.Values.Radius == 5, "A natural scale change is rebased without losing original radius.");
var savedMode = JsonSerializer.Deserialize<ObjectScaleSettings>(JsonSerializer.Serialize(
    new ObjectScaleSettings { LegacyDrMode = true, Rules = [new() { Value = "456", Scale = .4f }] }));
Check(savedMode is { LegacyDrMode: true, Enabled: false } && savedMode.Rules.Single().Scale == .4f,
    "Compatibility mode and rule values persist without enabling the feature.");
ScaleScenarios.Run(Check);
if (args is ["--verify-settings"])
{
    // Optional local-only input. Neither names nor IDs are printed or written.
    using var document = JsonDocument.Parse(Console.In.ReadToEnd());
    var current = document.RootElement.GetProperty("ObjectScale").Deserialize<ObjectScaleSettings>()!;
    var previous = JsonSerializer.Serialize(current);
    current.Normalize();
    Check(previous == JsonSerializer.Serialize(current), "Existing scale configuration changed on load.");
    Check(current.Snapshot.Length == current.Rules.Count(r => r.Enabled), "An enabled rule did not compile.");
    foreach (var r in current.Snapshot)
    {
        var match = new ScaleSubject(r.Name, (uint)r.Number, r.Number, (int)r.Number, (int)r.Number);
        Check(r.Matches(match), "Saved rule did not match");
        Check(MathF.Abs(ObjectScaleMath.NameplateY(0, 10, r) -
            (10 * (r.FollowNameplate ? r.Scale : 1) + r.NameplateOffsetY)) < .0001f, "Saved height mismatch");
    }
    Console.WriteLine($"Unchanged settings, {current.Snapshot.Length} active rules checked.");
}
Console.WriteLine($"Passed {checks} object-scale, legacy-redraw ownership, hook lifecycle and settings checks.");
