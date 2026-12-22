using System.Text.Json;
using WayneComboTimer;

int checks = 0;
void Check(bool condition, string description)
{
    checks++;
    if (!condition) throw new InvalidOperationException(description);
}
Check(JsonSerializer.Deserialize<PanelPreferences>("{}") is { CompactView:false }, "Old settings start full");
var compact = new PanelPreferences { CompactView=true, Favorites=123, Motion=false };
Check(JsonSerializer.Deserialize<PanelPreferences>(JsonSerializer.Serialize(compact)) is { CompactView:true, Favorites:123, Motion:false }, "Compact persistence");
foreach(int h in new[]{ 13,17,24,32 })
    for(int w=200;w<=2100;w+=5)
    {
        int cols=PanelIndex.Columns(w,h,8);
        Check(cols is >=1 and <=3 && (cols==1 || w>=cols*16*h+(cols-1)*8) && (cols==3 || w<(cols+1)*16*h+cols*8),"Responsive grid");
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
oldWindow.Upgrade();
Check(oldWindow.Mode == PanelIndex.Gold && oldWindow.Alpha == 94 && oldWindow.Motion, "Stock settings upgrade");
Check(PanelIndex.MenuOrder.SequenceEqual(new[] {7,3,0}) && PanelIndex.Palettes.Count==3, "Three themes only");
oldWindow.Select(3);
oldWindow.Upgrade();
Check(oldWindow.Mode==3 && oldWindow.Opacity==85,"Frost stays selected");
foreach (int legacy in Enumerable.Range(0,8))
{
    var before = new PanelPreferences { Theme=legacy, BackgroundRgb=0x345678, Opacity=72 };
    before.Upgrade();
    Check(before.Mode==(legacy is 0 or 3 ? legacy : 7) && before.Background==0x345678 && before.Alpha==72,"Custom material survives migration");
}
var stars = new PanelPreferences();
var allIds = FeatureCategories.All.SelectMany(g=>g.Features).ToArray();
foreach(int id in allIds) stars.ToggleStar(id);
var copy = System.Text.Json.JsonSerializer.Deserialize<PanelPreferences>(System.Text.Json.JsonSerializer.Serialize(stars))!;
Check(allIds.All(copy.Starred) && !copy.Starred(9),"All favorites retained including IDs above 31");
foreach(int id in allIds) copy.ToggleStar(id);
Check(copy.Favorites==0,"Unstar restores empty set");
foreach(float zoom in new[] {1f,1.25f,1.5f,2f})
for(int width=300;width<=3840;width++)
{
    var (rail,list)=PanelIndex.Widths(width,zoom);
    Check((rail>0)==(width>=890*zoom) && (list>0)==(width>=650*zoom),"Responsive layout breakpoints");
    Check(list==0 || width-rail-list>=380*zoom,"Room for detail pane");
}
static long MeasureNavigation(PanelPreferences panel)
{
    long start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<100000;i++)
    {
        var widths=PanelIndex.Widths(1604,1);
        if (widths.Rail<=0 || !panel.Starred(i%8)) throw new InvalidOperationException();
    }
    return GC.GetAllocatedBytesForCurrentThread()-start;
}
MeasureNavigation(stars);
Console.WriteLine($"Layout and favorite checks x100000 allocated {MeasureNavigation(stars)} bytes");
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
Check(new PanelPreferences{Opacity = -10, Theme = 8}.Alpha == 40 && new PanelPreferences{Theme = 8}.Mode == PanelIndex.Gold, "Invalid theme bounds");
var limits = new PanelPreferences{Rounding=30, Gradient=-1, Reflection=200, BackgroundRgb=int.MaxValue, Opacity=130};
Check(limits.Radius==20 && limits.Tint==0 && limits.Shine==1 && limits.Background==0x101926 && limits.Alpha==100, "Material limits");
var bag=new Dictionary<uint,ushort>{{1,5},{2,7}};
Check(IndependentRules.SelectParts([1,2,0],bag,false).SequenceEqual(new ushort[]{5,7}),"Complete set");
Check(!IndependentRules.SelectParts([1,3,0],bag,false).Any(),"No incomplete outfit");
Check(IndependentRules.SelectParts([1,3,0],bag,true).Single()==5,"Partial outfit on request");
Check(!IndependentRules.NeedsPart(9999,0,0) && !IndependentRules.NeedsPart(0,1,0) && IndependentRules.NeedsPart(9999,1,0) && IndependentRules.NeedsPart(9999,0,1),"Fill eligible slots only");
Check(IndependentRules.ResolveStores(1,new(){{1,[2,3]},{2,[1,3,4]}},[3,4]).SequenceEqual(new uint[]{3,4}),"Cycles and duplicates");
for(int bits=0;bits<1024;bits++)
{
    var enabled=Enumerable.Range(32,10).Where(id=>(bits & (1<<(id-32)))!=0).ToHashSet();
    var cfg=new IndependentSettings{Enabled=new(enabled),Discard=[7,8],FillSets=true,IncludePartialSets=true};
    var prefs=new PanelPreferences{Favorites=((long)bits<<32)|0x80000001L};
    cfg.Migrate(prefs);
    cfg.Migrate(prefs);
    Check(cfg.Enabled.SetEquals(enabled.Where(id=>id is >=33 and <=36)),"Only inventory retained");
    Check(prefs.Favorites==(((long)(bits & 30)<<32)|0x80000001L),"Unrelated favorites preserved");
    Check(cfg.Discard.SequenceEqual(new uint[]{7,8}) && cfg.FillSets && cfg.IncludePartialSets,"Preserve inventory settings");
}
if(args.Length==2)
{
    using var snap=JsonDocument.Parse(File.ReadAllBytes(args[1]));
    var section=snap.RootElement.GetProperty("Independent");
    var panel=snap.RootElement.GetProperty("Panel").Deserialize<PanelPreferences>() ?? throw new InvalidDataException();
    var opts=new JsonSerializerOptions{IncludeFields=true};
    var migrated=section.Deserialize<IndependentSettings>(opts) ?? throw new InvalidDataException();
    migrated.Migrate(panel);
    var serialized=JsonSerializer.SerializeToElement(migrated,opts);
    Check(serialized.EnumerateObject().Select(e=>e.Name).Order().SequenceEqual(new[]{"Discard","Enabled","FillSets","IncludePartialSets"}),"No island fields after save");
    Check(migrated.Discard.SequenceEqual(section.GetProperty("Discard").EnumerateArray().Select(x=>x.GetUInt32())) &&
        migrated.Enabled.SetEquals(section.GetProperty("Enabled").EnumerateArray().Select(x=>x.GetInt32()).Where(i=>i is >=33 and <=36)) &&
        migrated.FillSets==section.GetProperty("FillSets").GetBoolean() &&
        migrated.IncludePartialSets==section.GetProperty("IncludePartialSets").GetBoolean(),"Installed inventory settings preserved");
}
if(args.Length is 1 or 2)
{
    var profile=InventoryProfile.Read(args[0]);
    Check(profile.Items.Count==170 && profile.Quality,"Local profile without island data");
}
byte[] rawNote=[2,16,1,3,65];
var nativeNote=ShopNote.Append(rawNote,"商店",false);
Check(nativeNote.AsSpan().StartsWith(rawNote) && nativeNote[5]==10 && rawNote.Length==5,"Native item description preserved");
Check(ShopNote.Append(nativeNote,"商店",false).Length==0 && ShopNote.Append(rawNote,"",false).Length==0,"No duplicate tooltip");
Check(ShopNote.Append(rawNote,"商店",true).SequenceEqual(System.Text.Encoding.UTF8.GetBytes("商店")),"Do not show prior item");
Check(IndependentRules.CanDiscard(99,true,false,[99u]) && !IndependentRules.CanDiscard(99,false,false,[99u]) &&
    !IndependentRules.CanDiscard(99,true,true,[99u]) && !IndependentRules.CanDiscard(100,true,false,[99u]),"Discard exclusions");
Check(new IndependentSettings().Enabled.Count==0 && new IndependentSettings().Discard.Count==0,"Safe upgrade");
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
