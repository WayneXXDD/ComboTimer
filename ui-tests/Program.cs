using System.Text.Json;
using WayneComboTimer;

int checks = 0;
void Check(bool condition, string description)
{
    checks++;
    if (!condition) throw new InvalidOperationException(description);
}
var original = new UiGeometry(654, 200, 621, 9, 1.25f, .75f);
var lease = new UiGeometryLease(original);
var enlarged = lease.Apply(original, new(Width: 754, X: 721));
Check(lease.Restore(enlarged) == original, "Disable must restore the original width and position.");
var changedElsewhere = enlarged with { Width = 800, Y = 42, ScaleX = 3, ScaleY = 4 };
var restored = lease.Restore(changedElsewhere);
Check(restored.Width == 800 && restored.Y == 42 && restored.ScaleX == 3 && restored.ScaleY == 4,
    "Cleanup must preserve external changes and fields this module never owned.");
Check(restored.X == original.X, "An unchanged owned field must still restore independently.");
var imeLease = new UiGeometryLease(original);
var scaled = imeLease.Apply(original, new(ScaleX: 2, ScaleY: 2));
scaled = imeLease.Apply(scaled, new(ScaleX: 3, ScaleY: 3));
Check(scaled.ScaleX == 3 && scaled.ScaleY == 3, "Editing the scale must use absolute values without compounding.");
Check(imeLease.Restore(scaled) == original, "Multiple scale edits must retain the initial asymmetric baseline.");
Check(imeLease.Restore(scaled with { ScaleY = 7 }).ScaleY == 7 &&
    imeLease.Restore(scaled with { ScaleY = 7 }).ScaleX == original.ScaleX,
    "Another module's axis must survive while our other axis restores.");
Check(imeLease.Restore(original) == original, "Already restored values must be harmless.");

foreach (var pair in new (ushort Before, ushort After)[] { (654,754), (640,740), (649,749), (646,746) })
    Check(DyePreviewLayout.WindowWidth(pair.Before) == pair.After, "Source window width mismatch.");
Check(DyePreviewLayout.WindowWidth(999) is null, "Unrecognized widths must remain unchanged.");
Check(DyePreviewLayout.AddonNode(70) == new UiPatch(Y:56), "Preview vertical position mismatch.");
Check(DyePreviewLayout.AddonNode(71) == new UiPatch(330,550,-6,1), "Preview geometry mismatch.");
Check(DyePreviewLayout.AddonNode(17) == new UiPatch(Width:386), "Equipment container mismatch.");
for (uint id = 72; id <= 80; id++)
    Check(DyePreviewLayout.AddonNode(id) == new UiPatch(X:24+28*(id-72),Y:556), "Gear control placement mismatch.");
Check(DyePreviewLayout.AddonNode(81) is null && DyePreviewLayout.AddonNode(69) is null, "Other addon nodes must not be moved.");
Check(DyePreviewLayout.PreviewNode(3) == new UiPatch(330,550) &&
    DyePreviewLayout.PreviewNode(5) == new UiPatch(330,550) &&
    DyePreviewLayout.PreviewNode(4) == new UiPatch(322,542), "Preview inner geometry mismatch.");

Check(!new DyePreviewSettings().Enabled && !new ImeSettings().Enabled, "New features must start off.");
var old = JsonSerializer.Deserialize<Envelope>("{\"ExistingValue\":17,\"Ime\":{\"Scale\":1.7}}")!;
Check(old.ExistingValue == 17 && old.Ime.Scale == 1.7f && !old.DyePreview.Enabled,
    "Adding named feature settings must preserve existing fields and settings.");
Check(ImeConfigImport.ApplyOnce(old.Ime, new[] { 3f }) && old.Ime.Scale == 1.7f,
    "Automatic source import must not overwrite an existing Nexus scale.");
var imported = new ImeSettings();
Check(ImeConfigImport.ApplyOnce(imported, new[] { 2.5f, 2.5f }) && imported.Scale == 2.5f && !imported.Enabled,
    "A unique source scale must import without enabling the feature.");
Check(!ImeConfigImport.ApplyOnce(imported, new[] { 4f }) && imported.Scale == 2.5f,
    "An update must not repeat import over saved settings.");
var ambiguous = new ImeSettings();
ImeConfigImport.ApplyOnce(ambiguous, new[] { 2.5f, 3f });
Check(ambiguous.Scale == 2 && ambiguous.ImportComplete, "Conflicting sources must not be picked arbitrarily.");
foreach (string json in new[] { "{}", "[]", "null", "{", "{\"Scale\":0}", "{\"Scale\":-1}",
    "{\"Scale\":11}", "{\"Scale\":1e99}", "{\"Scale\":\"two\"}" })
    Check(ImeConfigImport.Parse(json) is null, "Invalid source settings must be skipped: " + json);
Check(ImeConfigImport.Parse("{\"Scale\":2.5,}") == 2.5f, "Source numeric scale must parse.");
Check(ImeConfigImport.Parse("{\"Scale\":0.1}") == .1f && ImeConfigImport.Parse("{\"Scale\":10}") == 10,
    "Supported boundary scales must be accepted.");
Check(ImeConfigImport.Parse(new string(' ',65537)) is null, "Oversized source settings must be rejected.");
foreach (float value in new[] { float.NaN, float.PositiveInfinity, 0, -.5f, 11 })
{
    var settings = new ImeSettings { Scale = value };
    settings.Normalize();
    Check(settings.Scale == 2, "Invalid persisted scale must recover to 2x.");
}
var saved = JsonSerializer.Deserialize<ImeSettings>(JsonSerializer.Serialize(imported))!;
Check(saved.ImportComplete && saved.Scale == 2.5f && !saved.Enabled, "Saved import and switch must survive reload.");
Check(FeatureCategories.All[1].Features.SequenceEqual(new[] {1,2,4,3,10,11,15,16,23}),
    "New UI features must be appended without changing existing IDs.");
Check(FeatureCategories.All.SelectMany(c => c.Features).Where(id => id < FeatureCategories.AutoFate).Order()
    .SequenceEqual(Enumerable.Range(0, 24).Where(id => id != 9)),
    "Every existing feature must retain its ID, with only the retired Auto Refocus slot omitted.");
Check(FeatureCategories.All.Single(c => c.Name == "Fate").Features.SequenceEqual(
    new[] { FeatureCategories.AutoFate, FeatureCategories.FateDependencies, FeatureCategories.FateChocobo,
        FeatureCategories.FateGreens, FeatureCategories.FateRefuseTrade, FeatureCategories.FateDutyRecovery,
        FeatureCategories.FateInstanceSwitch, FeatureCategories.FateItemSubmit }),
    "The Fate category must own the automation, dependency page and all six support modules.");

var oldWindow = System.Text.Json.JsonSerializer.Deserialize<Envelope>("{}")!.Panel;
Check(oldWindow.Mode == PanelIndex.Frost && oldWindow.Alpha == 85 && oldWindow.Motion, "Old settings use Frost.");
Check(PanelIndex.MenuOrder.Order().SequenceEqual(Enumerable.Range(0,7)), "Seven distinct presets");
foreach (int mode in PanelIndex.MenuOrder)
{
    var theme = new PanelPreferences {Theme = mode, Opacity=74, AccentRgb=0x987654, Motion=false,
        Reflection=67, Gradient=42, BorderRgb=0x456789, BackgroundRgb=0x121936, Rounding=17};
    var savedPanel = System.Text.Json.JsonSerializer.Serialize(theme);
    var restoredPanel = System.Text.Json.JsonSerializer.Deserialize<PanelPreferences>(savedPanel)!;
    Check(restoredPanel.Border==0x456789 && restoredPanel.Background==0x121936 && restoredPanel.Radius==17 &&
        restoredPanel.Reflection==67 && restoredPanel.Gradient==42,"User material settings retained");
    if (mode != 0)
    {
        theme.Select(mode);
        var palette = PanelIndex.Palettes[mode];
        Check(theme.Background==palette.Background && theme.Border==palette.Border && theme.Accent==palette.Accent &&
            theme.Alpha==palette.Alpha && !theme.Motion, "Restore palette, preserve motion");
    }
    Check(restoredPanel.Mode == mode && restoredPanel.Alpha == 74 && restoredPanel.Accent == 0x987654 && !restoredPanel.Motion, "Theme round trip");
}
Check(new PanelPreferences{Opacity = -10, Theme = 8}.Alpha == 40 && new PanelPreferences{Theme = 8}.Mode == PanelIndex.Frost, "Invalid theme bounds");
var limits = new PanelPreferences{Rounding=30, Gradient=-1, Reflection=200, BackgroundRgb=int.MaxValue, Opacity=130};
Check(limits.Radius==20 && limits.Tint==0 && limits.Shine==1 && limits.Background==0x101926 && limits.Alpha==100, "Material limits");
foreach (var group in FeatureCategories.All)
foreach (int id in group.Features)
{
    string entry = PanelIndex.Entry(id, group.Name, "Test");
    Check(PanelIndex.Match(entry, [group.Name.ToLowerInvariant(), "TEST"]) && !PanelIndex.Match(entry, ["missing"]), "Category + term");
}
Check(PanelIndex.Match(PanelIndex.Entry(23,"UI","Camera Zoom"), ["視距","fov"]), "Camera aliases");
Check(PanelIndex.Match(PanelIndex.Entry(8,"Combat","Movement Speed"), ["移速","黑名單"]), "Speed aliases");
Check(PanelIndex.Step(0,true,0,false)==1 && PanelIndex.Step(1,false,0,false)==0, "Disabled animation");
foreach (int rate in new[] {30,60,144,240})
{
    float state=0;
    for(int tick=0; tick < rate; tick++) state=PanelIndex.Step(state,true,1f/rate,true);
    Check(state == 1 && PanelIndex.Step(state,true,1f/rate,true)==state,"Animation settles");
}
Console.WriteLine($"PASS: {checks} UI ownership, geometry, migration and source-import checks.");
internal sealed class Envelope
{
    public PanelPreferences Panel { get; set; } = new();
    public int ExistingValue { get; set; }
    public DyePreviewSettings DyePreview { get; set; } = new();
    public ImeSettings Ime { get; set; } = new();
}
