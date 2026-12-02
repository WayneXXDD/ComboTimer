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
Console.WriteLine($"Passed {checks} object-scale rule, ownership, non-compounding, nested-update, nameplate-height and settings checks.");
