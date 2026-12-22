using System.Text.Json;
using WayneComboTimer;

int checks = 0;
void Check(bool condition, string text)
{
    checks++;
    if (!condition) throw new InvalidOperationException(text);
}
var settings = new RoutineToolsSettings();
for (int i = 0; i < 5; i++) Check(!settings.Enabled(i), "New modules must start off.");
settings.SetEnabled(0,true); settings.SetEnabled(3,true);
var saved = JsonSerializer.Deserialize<RoutineToolsSettings>(JsonSerializer.Serialize(settings))!;
Check(saved.Repair.Enabled && saved.PartyFinder.Enabled && !saved.Talk.Enabled &&
    !saved.Cutscene.Enabled && !saved.Fade.Enabled, "Five switches must remain independent after reload.");
var old = JsonSerializer.Deserialize<ConfigEnvelope>("{\"Original\":17,\"Modules\":[true,false,true]}")!;
Check(old.Original == 17 && old.Modules.SequenceEqual(new[] {true,false,true}) &&
    !old.RoutineTools.Repair.Enabled, "Adding a named settings group must preserve original configuration.");
settings.Repair.RepairThreshold = float.NaN;
settings.PartyFinder.PageSize = 1000;
settings.Cutscene.WhitelistZones.Add(0);
settings.Normalize();
Check(settings.Repair.RepairThreshold == 20 &&
    settings.PartyFinder.PageSize == 100 && !settings.Cutscene.WhitelistZones.Contains(0),
    "Malformed persisted fields must normalize without enabling a module.");

var zone = new AutoCutsceneSettings();
zone.BlacklistZones.Add(42);
Check(RoutineRules.CutsceneZone(zone,0) && !RoutineRules.CutsceneZone(zone,42) &&
    RoutineRules.CutsceneZone(zone,43), "Blacklist mode must include the source behavior before a local player loads.");
zone.WorkMode = true; zone.WhitelistZones.Add(43);
Check(RoutineRules.CutsceneZone(zone,43) && !RoutineRules.CutsceneZone(zone,42),
    "Whitelist mode must limit operation to selected territories.");
Check(!RoutineRules.CutsceneZone(new() { WorkMode = true },43), "An empty whitelist must do nothing.");
foreach (string name in new[] {"Logo","Talk","SelectYesno","NowLoading","FadeFront","_EnemyList"})
    Check(!RoutineRules.FadeAddon(name), "Fade suppression must not intercept unrelated addons: " + name);
Check(RoutineRules.FadeAddon("FadeMiddle") && RoutineRules.FadeAddon("FadeBack"),
    "Only the source fade addons should be suppressed.");

RepairGear Gear(int slot, ushort condition = 1000, uint grade = 1, uint job = 8, uint id = 100)
    => new(slot,id,0,condition,job,50,grade);
var items = new[] {Gear(0), Gear(1), Gear(2,29000,2), Gear(3,30000)};
Check(RoutineRules.RepairTrigger(items,20) && !RoutineRules.RepairTrigger(items,0),
    "A damaged item must trigger repair only above a nonzero threshold.");
Check(!RoutineRules.RepairTrigger(new[] { Gear(0,6000) },20),
    "Threshold equality must retain the source's strictly-below rule.");
var levels = new Dictionary<uint,int> { [8] = 50 };
var plan = RepairPlan.Self(items, levels, new[] {new RepairMaterial(1,500,1),new RepairMaterial(2,501,1)});
Check(plan.Count == 2 && plan.Select(i=>i.Slot).Distinct().Count() == 2,
    "Two materials must never be scheduled for three repairs.");
Check(plan[0].Slot == 0 && plan[1].Slot == 1, "Lower condition and slot order must be stable.");
Check(RepairPlan.Self(items, new Dictionary<uint,int> { [8]=49 },
    new[] {new RepairMaterial(9,500,99)}).Count == 0, "Insufficient crafting level must never be scheduled.");
Check(RepairPlan.Self(new[] {Gear(0,1000,3)},levels,
    new[] {new RepairMaterial(2,500,99)}).Count == 0, "Lower-grade dark matter must not repair higher-grade gear.");
Check(RepairPlan.Self(new[] {Gear(0,1000,2)},levels,
    new[] {new RepairMaterial(3,500,1)}).Count == 1, "Higher-grade material must be usable for lower-grade gear.");
Check(RepairPlan.Self(new[] {Gear(0,30000),Gear(1,40000)},levels,
    new[] {new RepairMaterial(9,500,99)}).Count == 0, "Full and over-repaired gear must not consume material.");
Check(RepairPlan.Self(items,levels,[]).Count == 0, "Missing materials must leave an empty plan.");
Check(!RepairPlan.SameEquipment(Gear(0),Gear(1)) &&
    !RepairPlan.SameEquipment(Gear(0),Gear(0) with {ItemId=101}) &&
    !RepairPlan.SameEquipment(Gear(0),Gear(0) with {Flags=1}) &&
    RepairPlan.SameEquipment(Gear(0),Gear(0,1500)),
    "Task revalidation must catch slot, item and quality changes while accepting durability acknowledgments.");

var initialPage=new PageSizeOwnership();
Check(initialPage.TryApply(0,100,out _) && initialPage.Restore(100)==0,"Initial PF setup must preserve its uninitialized original field.");
var page = new PageSizeOwnership();
Check(page.TryApply(50,100,out var changed) && changed == 100, "Known page values should accept supported size.");
Check(page.TryApply(100,75,out changed) && changed == 75 && page.Restore(75) == 50,
    "Several edits must restore the original native page size.");
Check(page.Restore(30) == 30, "A value changed externally must survive restoration.");
foreach (short invalid in new short[] { -1,101,short.MaxValue })
    Check(!new PageSizeOwnership().TryApply(invalid,100,out _), "Unexpected layout values must fail closed.");
foreach (int invalid in new[] {-1,0,101,int.MaxValue})
    Check(!new PageSizeOwnership().TryApply(50,invalid,out _), "Invalid desired page sizes must not write.");
page.Clear(); Check(page.Restore(100) == 100, "A finalized addon must release its old ownership.");

bool WithJson(string json, Func<JsonElement,bool> apply)
{
    using var doc = JsonDocument.Parse(json);
    return apply(doc.RootElement);
}
var repair = new AutoRepairSettings();
Check(WithJson("{\"RepairThreshold\":35,\"AllowNPCRepair\":false,\"PrioritizeNPCRepair\":true}",
    r=>RoutineImport.ImportRepair(repair,r)) && repair.RepairThreshold == 35 &&
    !repair.AllowNPCRepair && repair.PrioritizeNPCRepair && !repair.Enabled,
    "DR repair values must import without enabling the feature.");
foreach (string invalid in new[] {"null","[]","{}","{\"RepairThreshold\":\"20\"}",
    "{\"RepairThreshold\":-1}","{\"RepairThreshold\":101}","{\"RepairThreshold\":20,\"AllowNPCRepair\":7}"})
{
    float before = repair.RepairThreshold; bool allow = repair.AllowNPCRepair;
    Check(!WithJson(invalid,r=>RoutineImport.ImportRepair(repair,r)) &&
        repair.RepairThreshold == before && repair.AllowNPCRepair == allow,
        "Invalid repair import must be atomic: " + invalid);
}
var cutscene = new AutoCutsceneSettings();
Check(WithJson("{\"WorkMode\":true,\"WhitelistZones\":{\"$values\":[42,43]},\"BlacklistZones\":[99]}",
    r=>RoutineImport.ImportCutscene(cutscene,r)) && cutscene.WorkMode &&
    cutscene.WhitelistZones.SetEquals(new uint[]{42,43}) && cutscene.BlacklistZones.SetEquals(new uint[]{99}) &&
    !cutscene.Enabled, "DR zone modes and Newtonsoft collection wrappers must import.");
foreach (string invalid in new[] { "{\"WorkMode\":true,\"WhitelistZones\":null,\"BlacklistZones\":[]}",
    "{\"WorkMode\":false,\"WhitelistZones\":[],\"BlacklistZones\":[\"bad\"]}" })
    Check(!WithJson(invalid,r=>RoutineImport.ImportCutscene(cutscene,r)) && cutscene.WorkMode &&
        cutscene.WhitelistZones.SetEquals(new uint[]{42,43}), "Invalid zone imports must preserve existing rules.");
var importedPage = new PartyFinderPageSettings();
Check(WithJson("{\"PageSize\":75}",r=>RoutineImport.ImportPage(importedPage,r)) &&
    importedPage.PageSize == 75 && !importedPage.Enabled, "DR page count must import without its switch.");
foreach (string invalid in new[] {"null","{}","{\"PageSize\":\"75\"}","{\"PageSize\":0}","{\"PageSize\":101}"})
    Check(!WithJson(invalid,r=>RoutineImport.ImportPage(importedPage,r)) &&
        importedPage.PageSize == 75, "Invalid page import must not replace saved values.");


// Exercise actual first-load import IO in isolated CI-only temporary directories.
string tempRoot = Path.Combine(Path.GetTempPath(), "nexus-routines-" + Guid.NewGuid().ToString("N"));
string dr = Path.Combine(tempRoot,"DailyRoutines");
Directory.CreateDirectory(dr);
string sourceRepair = "{\"RepairThreshold\":30,\"AllowNPCRepair\":false,\"PrioritizeNPCRepair\":true,\"Enabled\":true}";
File.WriteAllText(Path.Combine(dr,"AutoRepair.json"),sourceRepair);
File.WriteAllText(Path.Combine(dr,"PFPageSizeCustomize.json"),"{\"PageSize\":80}");
File.WriteAllText(Path.Combine(dr,"AutoCutsceneSkip.json"),
    "{\"WorkMode\":true,\"WhitelistZones\":[42],\"BlacklistZones\":[]}");
var firstLoad = new RoutineToolsSettings();
Check(RoutineImport.ReadOnce(firstLoad,tempRoot) && firstLoad.Repair.RepairThreshold == 30 &&
    !firstLoad.Repair.AllowNPCRepair && firstLoad.Repair.PrioritizeNPCRepair &&
    firstLoad.PartyFinder.PageSize == 80 && firstLoad.Cutscene.WorkMode &&
    firstLoad.Cutscene.WhitelistZones.Contains(42), "All three known source files must import once.");
Check(Enumerable.Range(0,5).All(i=>!firstLoad.Enabled(i)),
    "Source enable flags must not turn on new Nexus features.");
Check(File.ReadAllText(Path.Combine(dr,"AutoRepair.json")) == sourceRepair,
    "Reading source settings must never modify them.");
File.WriteAllText(Path.Combine(dr,"AutoRepair.json"),"{\"RepairThreshold\":60}");
Check(!RoutineImport.ReadOnce(firstLoad,tempRoot) && firstLoad.Repair.RepairThreshold == 30,
    "Later source updates must not overwrite imported Nexus settings.");
var protectedSettings = new RoutineToolsSettings();
protectedSettings.Repair.RepairThreshold = 45;
protectedSettings.PartyFinder.PageSize = 70;
protectedSettings.Cutscene.BlacklistZones.Add(99);
RoutineImport.ReadOnce(protectedSettings,tempRoot);
Check(protectedSettings.Repair.RepairThreshold == 45 && protectedSettings.PartyFinder.PageSize == 70 &&
    protectedSettings.Cutscene.BlacklistZones.SetEquals(new uint[]{99}),
    "Existing non-default Nexus values must be protected from automatic imports.");
string other = Path.Combine(tempRoot,"FuckDailyRoutines");
Directory.CreateDirectory(other);
File.WriteAllText(Path.Combine(other,"AutoRepair.json"),"{\"RepairThreshold\":10}");
var ambiguous = new RoutineToolsSettings();
RoutineImport.ReadOnce(ambiguous,tempRoot);
Check(ambiguous.Repair.RepairThreshold == 20, "Conflicting DR/FDR values must not be chosen arbitrarily.");
string malformedRoot = Path.Combine(tempRoot,"malformed");
Directory.CreateDirectory(Path.Combine(malformedRoot,"DailyRoutines"));
File.WriteAllText(Path.Combine(malformedRoot,"DailyRoutines","AutoRepair.json"),"not json");
var malformed = new RoutineToolsSettings();
RoutineImport.ReadOnce(malformed,malformedRoot);
Check(malformed.Repair.RepairThreshold == 20 && malformed.Repair.ImportComplete,
    "A malformed source file must leave defaults and must not break plugin initialization.");
// The CI runner discards these small isolated directories; no user configuration is touched.

Check(FeatureCategories.All.SelectMany(c=>c.Features).Order().SequenceEqual(Enumerable.Range(0,FeatureCategories.Last + 1).Where(id => id != 9 && id != 32)),
    "All stable feature IDs must appear exactly once.");
Check(FeatureCategories.All[0].Features.SequenceEqual(new[]{0,7,8}) &&
    FeatureCategories.All[2].Features.SequenceEqual(new[]{5,6}),
    "Existing Combat/System categories must be retained.");
// PointMenu uses a 32-bit completion mask, including the signed bit.
Check(RoutineRules.FirstIncomplete(3,3)==2 && RoutineRules.FirstIncomplete(3,7)==-1,"PointMenu selects the first unfinished entry.");
Check(RoutineRules.FirstIncomplete(32,int.MaxValue)==31 && RoutineRules.FirstIncomplete(32,-1)==-1,"PointMenu supports entry 32.");
Check(RoutineRules.FirstIncomplete(33,0)==-1 && RoutineRules.FirstIncomplete(0,0)==-1,"Malformed PointMenu counts must not read entries.");
Check(!new AutoTalkSettings().PauseWithControl && !new AutoCutsceneSettings().PauseWithControl,
    "Optional pause behavior must be opt-in; defaults retain original functionality.");
var selected=items.Where(g=>g.Condition<6000).ToArray();
var analysis=RepairPlan.Analyze(selected,levels,new[]{new RepairMaterial(1,500,2)});
Check(analysis.Self.Count==2 && !analysis.MaterialShortage,"Sufficient selected materials use source bulk repair.");
analysis=RepairPlan.Analyze(selected,levels,new[]{new RepairMaterial(1,500,1)});
Check(analysis.Self.Count==1 && analysis.MaterialShortage,"Insufficient materials use source individual repair.");
analysis=RepairPlan.Analyze(selected,new Dictionary<uint,int>{[8]=49},new[]{new RepairMaterial(1,500,2)});
Check(analysis.Self.Count==0 && !analysis.MaterialShortage,"Insufficient level is distinct from insufficient material.");
var released=new List<int>();
var lifetime=new RoutineHookLifetime();
lifetime.Add(new FakeHook(1,released)); lifetime.Add(new FakeHook(2,released,true)); lifetime.Add(new FakeHook(3,released));
try { lifetime.Enable(); Check(false,"Activation failure must surface."); } catch(InvalidOperationException) { Check(true,"Activation rolled back."); }
Check(released.SequenceEqual(new[]{3,2,1}),"Activation failure must release the entire set in reverse order.");
lifetime.Dispose(); Check(released.Count==3,"Repeated disposal must not release handles twice.");
var cleanup=new RoutineHookLifetime();
cleanup.Add(new FakeHook(1,released)); cleanup.Add(new FakeHook(2,released,false,true));
try { cleanup.Dispose(); Check(false,"Cleanup errors must surface."); } catch(AggregateException) { Check(true,"Cleanup error retained."); }
Check(released.TakeLast(2).SequenceEqual(new[]{2,1}),"One disable failure must not prevent another hook cleanup.");
byte[] code=new byte[256]; long start=1000;
void Registration(int offset,long function,long name)
{
    code[offset]=0x4c; code[offset+1]=0x8d; code[offset+2]=0x0d;
    BitConverter.GetBytes((int)(function-(start+offset+7))).CopyTo(code,offset+3);
    code[offset+10]=0x4c; code[offset+11]=0x8d; code[offset+12]=0x05;
    BitConverter.GetBytes((int)(name-(start+offset+17))).CopyTo(code,offset+13);
}
Registration(20,1400,2000);
Check(LuaRegistration.Resolve(code,start,"PlayCutScene",a=>a==2000?"PlayCutScene":null,a=>a is >=1000 and <2000)==1400,
    "Lua registration must resolve the exact named function.");
try { LuaRegistration.Resolve(code,start,"Missing",_=>null,_=>true); Check(false,"Missing Lua function must fail."); }
catch(InvalidOperationException) { Check(true,"Missing registration rejected."); }
Registration(60,1500,2000);
try { LuaRegistration.Resolve(code,start,"PlayCutScene",a=>a==2000?"PlayCutScene":null,_=>true); Check(false,"Ambiguous Lua function must fail."); }
catch(InvalidOperationException) { Check(true,"Ambiguous registration rejected."); }
Console.WriteLine($"PASS: {checks} routine import, repair planning, PointMenu, hook rollback, Lua resolution and page ownership checks.");

internal sealed class ConfigEnvelope
{
    public int Original { get; set; }
    public bool[] Modules { get; set; } = [];
    public RoutineToolsSettings RoutineTools { get; set; } = new();
}

internal sealed class FakeHook(int id,List<int> released,bool failEnable=false,bool failDisable=false) : IRoutineHook
{
    public void Enable() { if(failEnable) throw new InvalidOperationException("Expected activation failure."); }
    public void Disable() { if(failDisable) throw new InvalidOperationException("Expected disable failure."); }
    public void Dispose() => released.Add(id);
}
