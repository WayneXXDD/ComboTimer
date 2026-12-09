using System.Text.Json;
using WayneComboTimer;

int checks=0;
void Check(bool value,string message) { checks++; if(!value) throw new Exception(message); }
var baseline=new CameraZoomState(1.5f,20,6,6,6,.69f,.78f,.78f);
Check(baseline.Valid,"Normal camera snapshot rejected.");
var settings=JsonSerializer.Deserialize<CameraZoomSettings>("{}")!;
Check(!settings.Enabled && settings.ZoomEnabled && settings.FovEnabled,"An old config must not turn on the camera feature.");
Check(settings.MaxDistance==80 && settings.Fov==.78f,"Source defaults changed.");
Check(!settings.MinDistanceEnabled && settings.MinDistance == 1.5f, "Legacy settings must leave minimum zoom off.");
settings.Enabled=true; settings.MaxDistance=55; settings.Fov=1.1f; settings.ZoomEnabled=false;
var saved=JsonSerializer.Deserialize<CameraZoomSettings>(JsonSerializer.Serialize(settings))!;
Check(saved.Enabled && !saved.ZoomEnabled && saved.FovEnabled && saved.MaxDistance==55 && saved.Fov==1.1f,"Independent settings failed to round-trip.");
foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
{
 var s=new CameraZoomSettings {MaxDistance=bad,Fov=bad};s.Normalize();
 Check(s.MaxDistance==80 && s.Fov==.78f,"Non-finite settings must recover to defaults.");
}
var bounds=new CameraZoomSettings {MaxDistance=-20,Fov=-1};bounds.Normalize();
Check(bounds.MaxDistance==20 && bounds.Fov==.1f,"Lower setting bounds failed.");
bounds.MaxDistance=500;bounds.Fov=MathF.PI;bounds.Normalize();
Check(bounds.MaxDistance==100 && bounds.Fov==2,"Upper bounds must exclude singular FOV values.");
foreach(float max in new[]{20f,80f,100f})
foreach(float fov in new[]{.1f,.69f,.78f,1f,2f})
{
 var s=new CameraZoomSettings {ZoomEnabled=true,MaxDistance=max,FovEnabled=true,Fov=fov};
 var lease=new CameraZoomLease();var applied=lease.Apply(baseline,s);
 Check(applied.Valid && applied.MaxDistance==max && applied.Fov==fov,"Supported camera setting failed.");
 Check(applied.MinDistance==baseline.MinDistance,"The normal minimum zoom must be preserved.");
 Check(lease.Restore(applied)==baseline,"Disable must restore all still-owned values.");
}
var zoom=new CameraZoomLease();
var far=zoom.Apply(baseline,new(){FovEnabled=false,MaxDistance=80});
Check(far.Fov==baseline.Fov && far.MinFov==baseline.MinFov && far.MaxFov==baseline.MaxFov,"Zoom-only mode changed FOV.");
far=far with {Distance=75,InterpDistance=74,SavedDistance=75};
var closer=zoom.Apply(far,new(){FovEnabled=false,MaxDistance=40});
Check(closer.Distance==40 && closer.InterpDistance==40 && closer.SavedDistance==40,"Lowering the limit must clamp every saved distance.");
var restored=zoom.Restore(closer);
Check(restored.MaxDistance==20 && restored.Distance==20 && restored.InterpDistance==20 && restored.SavedDistance==20,"Disable must bring an extended camera back inside its old bound.");
var nearProfile = new CameraZoomSettings { ZoomEnabled = false, FovEnabled = false, MinDistanceEnabled = true, MinDistance = 0 };
var nearLease = new CameraZoomLease();
Check(nearProfile.HasAdjustment, "Minimum zoom alone must activate the controller.");
var near = nearLease.Apply(baseline, nearProfile);
Check(near == baseline with { MinDistance = 0 }, "Minimum-only mode must keep maximum zoom, current zoom and FOV.");
near = near with { Distance = .5f, InterpDistance = .3f, SavedDistance = 1f };
var restoredNear = nearLease.Restore(near);
Check(restoredNear == baseline with { Distance = 1.5f, InterpDistance = 1.5f, SavedDistance = 1.5f },
    "Restoring the original minimum must clamp only distances below it.");

nearProfile.MinDistance = 8f;
var raised = new CameraZoomLease().Apply(baseline, nearProfile);
Check(raised is { MinDistance: 8, MaxDistance: 20, Distance: 8, InterpDistance: 8, SavedDistance: 8 },
    "A higher minimum must apply to all three distance fields.");
var savedNear = JsonSerializer.Deserialize<CameraZoomSettings>(JsonSerializer.Serialize(nearProfile))!;
Check(savedNear.MinDistanceEnabled && savedNear.MinDistance == 8 && !savedNear.ZoomEnabled && !savedNear.FovEnabled,
    "Minimum settings must save independently.");

nearProfile.ZoomEnabled = true;
nearProfile.MaxDistance = 80f;
nearProfile.MinDistance = 70f;
var combined = new CameraZoomLease();
var extendedMinimum = combined.Apply(baseline, nearProfile);
Check(extendedMinimum is { MinDistance: 70, MaxDistance: 80 }, "The two distance settings must apply together.");
nearProfile.ZoomEnabled = false;
var gameMaximum = combined.Apply(extendedMinimum, nearProfile);
Check(gameMaximum is { MinDistance: 20, MaxDistance: 20, Distance: 20 },
    "Turning off maximum zoom must clamp the active minimum before restoring the original maximum.");
nearProfile.MinDistanceEnabled = false;
Check(combined.Apply(gameMaximum, nearProfile) is { MinDistance: 1.5f, MaxDistance: 20 },
    "Turning off the minimum must restore its original limit.");

nearProfile.MinDistanceEnabled = true;
nearProfile.MinDistance = 0f;
var ownership = new CameraZoomLease();
var firstMinimum = ownership.Apply(baseline, nearProfile);
var foreignMinimum = firstMinimum with { MinDistance = .4f, Distance = .6f };
Check(ownership.Restore(foreignMinimum) == foreignMinimum, "Do not overwrite a minimum set by another owner.");
var secondMinimum = ownership.Apply(baseline, nearProfile);
var foreignMaximum = secondMinimum with { MaxDistance = 1f, Distance = .6f };
Check(ownership.Restore(foreignMaximum) == foreignMaximum, "A minimum restore must not cross a foreign maximum.");
nearProfile.MinDistance = float.NaN;
nearProfile.Normalize();
Check(nearProfile.MinDistance == 1.5f, "An invalid minimum must reset to 1.5.");
nearProfile.MinDistance = -4f;
nearProfile.Normalize();
Check(nearProfile.MinDistance == 0f, "Minimum zoom must not accept a negative limit.");

var onlyFov=new CameraZoomLease();
var wide=onlyFov.Apply(baseline,new(){ZoomEnabled=false,Fov=1.2f});
Check(wide.MaxDistance==20 && wide.Distance==6 && wide.Fov==1.2f && wide.MaxFov==1.2f,"FOV-only mode touched zoom or failed to expand its bound.");
var both=new CameraZoomLease();
var active=both.Apply(baseline,new(){MaxDistance=80,Fov=1.2f});
var noFov=both.Apply(active,new(){MaxDistance=80,FovEnabled=false});
Check(noFov.MaxDistance==80 && noFov.Fov==baseline.Fov && noFov.MaxFov==baseline.MaxFov,"Turning off FOV must preserve the zoom feature.");
var foreign=new CameraZoomLease();
var ours=foreign.Apply(baseline,new(){MaxDistance=80,Fov=1.2f});
var other=ours with {MaxDistance=90,MinFov=.5f,MaxFov=1.5f,Fov=1.4f};
Check(foreign.Restore(other)==other,"Disable must not overwrite values already replaced by another owner.");
var partial=new CameraZoomLease();
var small=partial.Apply(baseline,new(){MaxDistance=80,Fov=.4f});
small=small with {MaxFov=.5f};
var safePartial=partial.Restore(small);
Check(safePartial.Valid && safePartial.MaxFov==.5f && safePartial.MinFov==.4f,"Partial ownership must not produce inverted FOV bounds.");
var resets=new CameraZoomLease();
resets.Apply(baseline,new(){MaxDistance=80,Fov=1.2f});
var again=resets.Apply(baseline,new(){MaxDistance=80,Fov=1.2f});
Check(resets.Restore(again)==baseline,"A game reset must not turn our applied limit into the new baseline.");
var id=new CameraZoomIdentity(1,2,3);var replacement=new CameraZoomIdentity(1,4,3);
var session=new CameraZoomSession();
var owned=session.Update(id,baseline,new(){MaxDistance=80,Fov=1.2f});
Check(session.HasLease,"Camera lease not acquired.");
Check(session.Restore(replacement,baseline)==baseline && !session.HasLease,"A replaced camera must never receive an old camera's restore.");
session.Update(id,baseline,new(){MaxDistance=80,Fov=1.2f});
Check(session.Update(replacement,baseline,new(){MaxDistance=50,Fov=1}) is {MaxDistance:50,Fov:1},"New camera did not acquire its own baseline.");
Check(session.Restore(replacement,session.Update(replacement,baseline,new(){MaxDistance=50,Fov=1}))==baseline,"Replacement camera restoration used an old baseline.");
session.Update(id,baseline,new());session.Forget();
Check(!session.HasLease && session.Restore(id,owned)==owned,"Handoff to another camera plugin must never write a restore.");
bool Ready(bool logged=true,bool player=true,bool between=false,bool cutscene=false,bool gpose=false,int index=0,int mode=1,bool auto=false)
 => CameraZoomRules.NormalView(logged,player,between,cutscene,gpose,index,mode,auto);
Check(Ready(),"Normal third-person view must be eligible.");
Check(!Ready(logged:false)&&!Ready(player:false)&&!Ready(between:true)&&!Ready(cutscene:true)&&!Ready(gpose:true),"Loading/cutscene/GPose must suspend updates.");
Check(!Ready(index:1)&&!Ready(index:2)&&!Ready(index:3)&&!Ready(index:4)&&!Ready(mode:0)&&!Ready(auto:true),"Special cameras and first person must not be modified.");
foreach(string plugin in new[]{"Cammy","EasyZoomReborn","CameraPlugin"})
{
 Check(CameraZoomRules.CameraPlugin(new[]{(plugin,true)})==plugin,"Known camera owner not detected.");
 Check(CameraZoomRules.CameraPlugin(new[]{(plugin,false)}) is null,"Unloaded camera plugin must not block the feature.");
}
Check(CameraZoomRules.CameraPlugin(new[]{("SomethingElse",true)}) is null,"Unrelated plugins must not block camera changes.");
foreach(var invalid in new[]{baseline with {MaxDistance=float.NaN},baseline with {MinFov=2,MaxFov=1},baseline with {Fov=MathF.PI},baseline with {Distance=float.PositiveInfinity}})
{
 Check(!invalid.Valid,"Invalid native camera values accepted.");
 try { new CameraZoomLease().Apply(invalid,new());throw new Exception("Unsafe snapshot was accepted."); }
 catch(ArgumentException) { checks++; }
}
// Regression: an extended world camera must never be clamped to 20 or have FOV reset
// merely because the player loads a territory or switches to a special camera.
foreach(var flags in new[]{(Zoom:true,Fov:true),(Zoom:true,Fov:false),(Zoom:false,Fov:true)})
{
 var profile=new CameraZoomSettings {MaxDistance=70,Fov=1.1f,ZoomEnabled=flags.Zoom,FovEnabled=flags.Fov};
 var travel=new CameraZoomSession();
 var travelling=travel.Update(id,baseline,profile);
 if(flags.Zoom) travelling=travelling with {Distance=68,InterpDistance=67,SavedDistance=68};
 var suspended=new[]{Ready(between:true),Ready(cutscene:true),Ready(gpose:true),Ready(mode:0),Ready(index:2),Ready(logged:false)};
 for(int zone=0;zone<3;zone++)
 {
  foreach(bool normal in suspended)
  {
   Check(travel.Update(id,travelling,profile,normal)==travelling,"Suspension restored/clamped the camera while still enabled.");
   Check(travel.HasLease,"Suspension discarded the baseline needed for disable/unload.");
  }
  Check(travel.Update(id,travelling,profile,Ready())==travelling,"Resume changed the user's current distance or FOV.");
 }
 var disabled=travel.Restore(id,travelling);
 Check(disabled.MaxDistance==20 && disabled.Fov==.78f,"Disable after repeated loading must still restore the original bounds and FOV.");
 Check(disabled.Distance==(flags.Zoom?20:6),"Disable after loading must clamp an extended distance only when zoom was owned.");
}
var minimumTravel = new CameraZoomSession();
var minimumTravelSettings = new CameraZoomSettings { ZoomEnabled = false, FovEnabled = false, MinDistanceEnabled = true, MinDistance = 0 };
var travelNear = minimumTravel.Update(id, baseline, minimumTravelSettings) with
{
    Distance = .6f,
    InterpDistance = .7f,
    SavedDistance = .8f,
};
Check(minimumTravel.Update(id, travelNear, minimumTravelSettings, normal: false) == travelNear
      && minimumTravel.Update(id, travelNear, minimumTravelSettings) == travelNear,
    "A territory transition must not restore or move a camera using the minimum setting.");
Check(minimumTravel.Restore(id, travelNear) is { MinDistance: 1.5f, Distance: 1.5f },
    "Disable after a territory transition must restore the original minimum.");

var changing=new CameraZoomSession();
var moving=changing.Update(id,baseline,new(){MaxDistance=70,Fov=1.1f}) with {Distance=60,InterpDistance=60,SavedDistance=60};
changing.Update(id,moving,new(),normal:false);
moving=moving with {Distance=45,InterpDistance=44,SavedDistance=45};
Check(changing.Update(id,moving,new(){MaxDistance=70,Fov=1.1f}).Distance==45,"Resume must not force an old cached zoom over a user/game change.");
Check(changing.Update(replacement,baseline,new(),normal:false)==baseline,"A replacement camera must remain untouched while loading.");
var newCamera=changing.Update(replacement,baseline,new(){MaxDistance=70,Fov=1.1f});
Check(changing.Restore(replacement,newCamera)==baseline,"A camera replaced during loading must get its own baseline.");
Console.WriteLine($"Camera Zoom checks passed: {checks}; includes repeated loading/special-camera hold and resume regressions.");
