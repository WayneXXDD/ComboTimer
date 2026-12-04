using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using WayneComboTimer;

int checks=0;
void Check(bool value,string message) { checks++; if(!value) throw new Exception(message); }
var settings=new SecretSettings();
Check(Enumerable.Range(0,5).All(i=>!settings.Enabled(i)),"All five new modules must default off.");
Check(settings.Fishing.PauseWhenPlayersAround,"Nearby-player pause must retain the FDR default.");
for(int feature=0;feature<5;feature++)
{
    settings.SetEnabled(feature,true);
    Check(settings.Enabled(feature),"Independent enable failed.");
    Check(Enumerable.Range(0,5).Where(i=>i!=feature).All(i=>!settings.Enabled(i)),"Switch affected another module.");
    settings.SetEnabled(feature,false);
}
settings.Fishing.PauseWhenPlayersAround=false; settings.SetEnabled(3,true);
var restored=JsonSerializer.Deserialize<SecretSettings>(JsonSerializer.Serialize(settings))!;
Check(restored.InstantReturn && !restored.Fishing.PauseWhenPlayersAround,"Secret settings must round-trip.");
var old=JsonSerializer.Deserialize<SecretSettings>("{}")!; old.Normalize();
Check(Enumerable.Range(0,5).All(i=>!old.Enabled(i)),"Old configurations must not enable native modules.");
foreach(bool enabled in new[]{false,true})
foreach(bool fishing in new[]{false,true})
foreach(bool pause in new[]{false,true})
foreach(bool players in new[]{false,true})
    Check(SecretRules.Fishing(enabled,fishing,pause,players)==(enabled&&fishing&&(!pause||!players)),"Fishing pause truth table failed.");
Check(SecretRules.Sprint(5,4) && SecretRules.Sprint(1,3),"Both Sprint entry points must be intercepted.");
Check(!SecretRules.Sprint(1,4)&&!SecretRules.Sprint(5,8)&&!SecretRules.Sprint(1,6),"Unrelated actions must be untouched.");
Check(SecretRules.SprintAction(49,-1,3)==31314,"Island sprint variant lost.");
Check(SecretRules.SprintAction(60,0,3)==43357,"Cosmic gatherer sprint variant lost.");
Check(SecretRules.SprintAction(60,-1,3)==3,"Combat jobs must retain normal Sprint.");
Check(SecretRules.SprintAction(0,0,3)==3,"Ordinary zones must retain normal Sprint.");
Check(SecretRules.Rotation(-MathF.PI)==0 && SecretRules.Rotation(MathF.PI)==65535,"Rotation endpoints mismatch.");
Check(SecretRules.Rotation(0)==32767,"Rotation conversion differs from source.");
Check(SecretRules.PathHash("123456789"u8)==0xcbf43926u,"Resource CRC32 mismatch.");
Check(FishingAnimationPaths.All.Count==96,"The complete fishing animation list must be retained.");
Check(FishingAnimationPaths.All.All(p=>p.StartsWith("chara/action/")&&p.EndsWith(".tmb")),"Unexpected resource outside fishing source list.");
Check(FishingAnimationPaths.All.Contains("CHARA/ACTION/FISHING/IDLE.TMB"),"Resource matching must ignore case.");
Check(FishingAnimationPaths.All.Contains("chara/action/fishing_chair/hooking_big_bt.tmb"),"Fishing chair resources missing.");
Check(FishingAnimationPaths.All.Contains("chara/action/fishing/reeling_lure.tmb"),"Lure resources missing.");
Check(FishingAnimationPaths.All.Contains("chara/action/event_base/event_base_fishing_stand_nomal.tmb"),"Source spelling must be preserved.");
Check(!FishingAnimationPaths.All.Contains("chara/action/attack.tmb"),"Unrelated resources must not be blocked.");
Check(Marshal.SizeOf<SecretActionPacket>()==56,"Packet storage must cover the final target field.");
Check(Marshal.OffsetOf<SecretActionPacket>(nameof(SecretActionPacket.TargetID)).ToInt32()==48,"Packet target offset mismatch.");
Check(Marshal.OffsetOf<SecretActionPacket>(nameof(SecretActionPacket.Sequence)).ToInt32()==38,"Packet sequence offset mismatch.");
Check(FeatureCategories.All.Count==5 && FeatureCategories.All[^1].Name=="Secret","Secret category missing.");
Check(FeatureCategories.All[^1].Features.SequenceEqual(new[]{17,18,19,20,21}),"Stable Secret IDs mismatch.");
Check(FeatureCategories.All.SelectMany(c=>c.Features).Order().SequenceEqual(Enumerable.Range(0,22)),"Feature IDs missing or duplicated.");
Check(FeatureLabels.For(7,"Object Scale")=="Object Scale（模組縮放）","Requested Object Scale wording changed.");
Check(FeatureLabels.For(9,"Auto Refocus")=="Auto Refocus（重新焦點）","Requested refocus wording changed.");
Check(FeatureLabels.For(11,"Larger IME")=="Larger IME（輸入法放大）","Requested IME wording changed.");
Check(FeatureLabels.For(16,"No UI Fade")=="No UI Fade（移除黒屏）","Requested fade wording changed.");
Check(FeatureLabels.For(17,"Walkable Casting")=="Walkable Casting（移除詠唱減速）","Requested casting wording changed.");
Check(FeatureLabels.For(21,"No Clip Mode")=="No Clip Mode（無視碰撞）","Requested collision wording changed.");
Check(FeatureLabels.For(18,"Fishing Animation")=="Fishing Animation（釣魚動畫）","Requested fishing wording changed.");
Check(FeatureLabels.For(19,"Instant Sprint")=="Instant Sprint（即刻衝刺）","Requested sprint wording changed.");
Check(FeatureLabels.For(20,"Instant Return")=="Instant Return（即刻返回）","Requested return wording changed.");
var order=new List<string>();
var life=new RoutineHookLifetime();
life.Add(new Probe("first",order)); life.Add(new Probe("second",order,true));
try{life.Enable();throw new Exception("Failed enable was accepted.");}catch(AggregateException){}catch(InvalidOperationException){}
Check(order.Contains("first:dispose")&&order.Contains("second:dispose"),"Partial activation must clean every hook.");
Check(order.IndexOf("second:dispose")<order.IndexOf("first:dispose"),"Hooks must restore in reverse order.");
Console.WriteLine($"Secret checks passed: {checks}");
sealed class Probe(string name,List<string> order,bool fail=false):IRoutineHook
{
    public void Enable(){order.Add(name+":enable");if(fail)throw new InvalidOperationException("expected");}
    public void Disable()=>order.Add(name+":disable");
    public void Dispose()=>order.Add(name+":dispose");
}
