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
        FeatureCategories.FateInstanceSwitch }),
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
foreach(var (key,zone,content) in new (string,uint,uint)[]{("ocn",1278,1093),("ocs",1278,1018),("bozja",915,735),
    ("zadnor",915,778),("anemos",628,283),("pagos",628,581),("pyros",628,598),("hydatos",628,639),("island",135,1),("diadem",886,753)})
{
    var gate=IndependentRules.Route(key);
    Check(gate.Zone==zone && gate.Content==content && gate.Point.Length()>0,"Entrance mapping "+key);
    Check(!IndependentRules.CanEnter(0,false,false,false,gate.Zone),"Reject unknown location");
}
Check(IndependentRules.Route("unknown")==default && !IndependentRules.CanEnter(0,false,false,false,0),"Unknown command");
foreach(var (key,zone) in new (string,uint)[]{("ardorum",1237),("phaenna",1291),("oizys",1310),("auxesia",1319)})
    Check(IndependentRules.Route(key).Zone==959 && IndependentRules.Route(key).Content==zone,"Cosmic mapping");
Check(IndependentRules.Hub(886)==418 && IndependentRules.Hub(915)==759 && IndependentRules.Hub(1278)==1185,"Transit hubs");
foreach(uint area in new uint[]{0,128,759,915,1346,1252})
    Check(IndependentRules.ExpectedZone(128,759,915,area)==(area is 0 or 128 or 759 or 915),"Unexpected zone cancellation");
foreach(var (id,index) in new (uint,int)[]{(1237,0),(1291,1),(1310,2),(1319,3),(0,-1),(959,-1)})
    Check(IndependentRules.Planet(id)==index,"Planet picker order");
Check(IndependentRules.GateNpc(959,1052581) && !IndependentRules.GateNpc(959,1052593)
    && !IndependentRules.GateNpc(959,1052592),"Drivingway entrance vs duplicate NPC");
Check(IndependentRules.GateNpc(1278,1053611) && !IndependentRules.GateNpc(1278,1053797),"Jeffroy entrance");
Check(IndependentRules.ExactOption(["Info","Travel","Exit"],"Travel")==1,"Localized menu");
Check(IndependentRules.ExactOption(["Travel","Travel"],"Travel")==-1,"No ambiguous selections");
Check(IndependentRules.ExactOption(["Travel to another area"],"Travel")==-1,"No partial selections");
Check(!IndependentRules.Exact("","") && !IndependentRules.Exact("Other","Travel"),"Unknown prompts");
foreach(long elapsed in new long[]{0,4999,5000,7500})
foreach(int attempts in new[]{1,2,3})
foreach(bool selected in new[]{false,true})
foreach(bool busy in new[]{false,true})
    Check(IndependentRules.RetryNpc(elapsed,attempts,selected,busy)==
        (elapsed>=5000 && attempts<3 && !selected && !busy),"Bounded entry interaction");
const string north="Journey to the Occult Crescent: North Horn.";
const string tower="Journey to the Occult Crescent: North Horn - The Forked Tower: Magic (Extreme).";
const string south="Journey to the Occult Crescent: South Horn.";
foreach(var menu in new[]{new[]{north,tower,south},new[]{tower,south,north},new[]{south,north,tower}})
{
    foreach(string label in new[]{north,south})
        Check(IndependentRules.IslandOption(menu,label,"Yes.","No.",false)==Array.IndexOf(menu,label),"Exact normal island only");
}
Check(IndependentRules.IslandOption([tower],north,"Yes.","No.",false)==-1,"Tower alone");
Check(IndependentRules.IslandOption([north,north],north,"Yes.","No.",false)==-1,"Duplicate island");
Check(IndependentRules.IslandOption(["Yes.","No."],north,"Yes.","No.",false)==-1,"Unprompted confirmation");
Check(IndependentRules.IslandOption(["No.","Yes."],north,"Yes.","No.",true)==1,"Reordered confirmation");
Check(IndependentRules.IslandOption(["Yes.","More"],north,"Yes.","No.",true)==-1,"Unrelated confirmation");
var bag=new Dictionary<uint,ushort>{{1,5},{2,7}};
Check(IndependentRules.SelectParts([1,2,0],bag,false).SequenceEqual(new ushort[]{5,7}),"Complete set");
Check(!IndependentRules.SelectParts([1,3,0],bag,false).Any(),"No incomplete outfit");
Check(IndependentRules.SelectParts([1,3,0],bag,true).Single()==5,"Partial outfit on request");
Check(!IndependentRules.NeedsPart(9999,0,0) && !IndependentRules.NeedsPart(0,1,0) && IndependentRules.NeedsPart(9999,1,0) && IndependentRules.NeedsPart(9999,0,1),"Fill eligible slots only");
Check(IndependentRules.ResolveStores(1,new(){{1,[2,3]},{2,[1,3,4]}},[3,4]).SequenceEqual(new uint[]{3,4}),"Cycles and duplicates");
foreach(bool legacy in new[]{true,false})
foreach(bool? ceFlag in new bool?[]{true,false,null})
foreach(bool? fateFlag in new bool?[]{true,false,null})
{
    var opt=new IndependentSettings{Dismount=legacy,DismountCe=ceFlag,DismountFate=fateFlag};
    Check(opt.ArriveCe==(ceFlag??legacy) && opt.ArriveFate==(fateFlag??legacy),"Independent dismount fallback");
}
if(args.Length==1)
{
    var importedProfile=IslandProfile.Read(args[0]);
    Check(importedProfile.Options.Order.Count==24 && importedProfile.Options.Discard.Count==170 && importedProfile.Quality,"Local profile");
    Check(importedProfile.Options.Range==5 && importedProfile.Options.OpenChest && importedProfile.Options.FaceRage && importedProfile.Options.ShowInfoButtons && importedProfile.Options.ReplaceRage,"Local settings");
    Check(importedProfile.Options.Enabled.Count==0,"No side effects on preview");
}
foreach(uint zone in new uint[]{0,1252,1346,1278})
foreach(var on in new[]{true,false})
foreach(int who in new[]{0,1,2})
foreach(uint kind in new uint[]{1,2})
foreach(uint id in new uint[]{41592,41593,3549})
    Check(IndependentRules.IsRage(zone,on,who,1,kind,id)==((zone==1252 || zone==1346) && on && who==1 && kind==1 && id==41593),"Rage scope");
Check(IndependentRules.ConfirmGate("Enter The Diadem?", "the diadem") && !IndependentRules.ConfirmGate("Discard item?", "The Diadem") &&
    !IndependentRules.ConfirmGate("Enter?", ""), "Do not confirm unrelated prompts");
var active = new HashSet<int>{33,34,35,36};
Check(!IndependentRules.SetGroup(active,true,i=>i==39) && active.Count==4,"Conflict must block the entire group");
Check(IndependentRules.SetGroup(active,true,i=>false) && active.SetEquals(Enumerable.Range(32,10)),"Enable all six");
Check(IndependentRules.SetGroup(active,false,i=>true) && active.SetEquals(new[]{33,34,35,36}),"Disable must preserve inventory");
for(int i=0;i<8;i++)
foreach(uint z in new uint[]{1252,1346,1278,0})
    Check(IndependentRules.ShowEvents((i&1)!=0,(i&2)!=0,z)==((i&3)==1 && z is 1252 or 1346),"No unsolicited event labels");
for(int count=1;count<=24;count++)
{
    var cells=new HashSet<(int,int)>();
    for(int i=0;i<count;i++)
    {
        var (col,row,n)=IndependentRules.Grid(i,count);
        Check(col>=0 && col<n && n<=5 && row<=4 && cells.Add((row,col)),"Five column job grid");
        Check(250-Math.Abs((col-(n-1)*.5)*84)>40,"Job name and icon fit");
    }
}
foreach(uint hub in new uint[]{0,1278,1252,1346,959})
foreach(uint content in new uint[]{0,1018,1093,1346,1252,1237})
for(int mask=0;mask<4;mask++)
    Check(IndependentRules.IslandMenu(hub,content,(mask&1)!=0,(mask&2)!=0)==
        (hub==1278 && (content==1018 || content==1093) && mask==1),"Only active island menu");
Check(IndependentRules.WithinEventRange(default,new(300,0,0)) &&
    !IndependentRules.WithinEventRange(default,new(300,0,1)) &&
    !IndependentRules.WithinEventRange(default,new(float.NaN,0,0)),"Event radius");
byte[] rawNote=[2,16,1,3,65];
var nativeNote=ShopNote.Append(rawNote,"商店",false);
Check(nativeNote.AsSpan().StartsWith(rawNote) && nativeNote[5]==10 && rawNote.Length==5,"Native item description preserved");
Check(ShopNote.Append(nativeNote,"商店",false).Length==0 && ShopNote.Append(rawNote,"",false).Length==0,"No duplicate tooltip");
Check(ShopNote.Append(rawNote,"商店",true).SequenceEqual(System.Text.Encoding.UTF8.GetBytes("商店")),"Do not show prior item");
Check(IndependentRules.Island(1346) && IndependentRules.Island(1252) && !IndependentRules.Island(1278),"Zone guard");
for(int i=0;i<16;i++) Check(IndependentRules.CanEnter((i&1)==0?1278u:1252u,(i&2)!=0,(i&4)!=0,(i&8)!=0)==(i==0),"Only enter from village when idle");
Check(IndependentRules.Match(["South Horn","North Horn"],"north horn")==1 && IndependentRules.Match(["South Horn","North Horn"],"Horn")==-1 && IndependentRules.Match(["Other"],"North")==-1,"No ambiguous entry");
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
