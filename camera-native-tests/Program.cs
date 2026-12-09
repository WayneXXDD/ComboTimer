using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using WayneComboTimer;

unsafe
{
 int checks=0;
 void Check(bool value,string message) {checks++;if(!value)throw new Exception(message);}
 Check(Marshal.OffsetOf<Camera>(nameof(Camera.Distance)).ToInt32()==0x124,"Current zoom field differs from reviewed Global SDK.");
 Check(Marshal.OffsetOf<Camera>(nameof(Camera.MinDistance)).ToInt32()==0x128,"Min zoom field differs from reviewed Global SDK.");
 Check(Marshal.OffsetOf<Camera>(nameof(Camera.MaxDistance)).ToInt32()==0x12c,"Max zoom field differs from reviewed Global SDK.");
 Check(Marshal.OffsetOf<Camera>(nameof(Camera.FoV)).ToInt32()==0x130,"FOV field differs from reviewed Global SDK.");
 Check(Marshal.OffsetOf<Camera>(nameof(Camera.MinFoV)).ToInt32()==0x134 && Marshal.OffsetOf<Camera>(nameof(Camera.MaxFoV)).ToInt32()==0x138,"FOV bound offsets changed.");
 Check(Marshal.OffsetOf<CameraManager>(nameof(CameraManager.Camera)).ToInt32()==0 && Marshal.OffsetOf<CameraManager>(nameof(CameraManager.ActiveCameraIndex)).ToInt32()==0x48,"Camera manager route changed.");
 var camera=(Camera*)NativeMemory.Alloc((nuint)sizeof(Camera));
 try
 {
  var bytes=new Span<byte>(camera,sizeof(Camera));bytes.Fill(0x5a);
  camera->MinDistance=1.5f;camera->MaxDistance=20;camera->Distance=6;camera->InterpDistance=6;camera->SavedDistance=6;
  camera->MinFoV=.69f;camera->MaxFoV=.78f;camera->FoV=.78f;
  var originalBytes=bytes.ToArray();
  var before=CameraZoomMemory.Read(camera);Check(before.Valid,"Scratch camera fixture invalid.");
  var lease=new CameraZoomLease();var applied=lease.Apply(before,new(){MaxDistance=80,Fov=1.2f});
  CameraZoomMemory.Write(camera,before,applied);
  Check(CameraZoomMemory.Read(camera)==applied,"Typed field adapter did not apply the planned state.");
  for(int i=0;i<bytes.Length;i++)
  {
   bool owned=i is >=0x124 and <0x128 or >=0x12c and <0x13c or >=0x18c and <0x190 or >=0x198 and <0x19c;
   if(!owned)Check(bytes[i]==originalBytes[i],"Camera update changed an unrelated field at "+i);
  }
  camera->Distance=75;camera->InterpDistance=74;camera->SavedDistance=73;
  var far=CameraZoomMemory.Read(camera);var restored=lease.Restore(far);
  CameraZoomMemory.Write(camera,far,restored);
  Check(camera->MaxDistance==20 && camera->Distance==20 && camera->InterpDistance==20 && camera->SavedDistance==20,"Zoom restore did not clamp all owned distance fields.");
  Check(camera->MinFoV==.69f && camera->MaxFoV==.78f && camera->FoV==.78f,"FOV restore failed.");
  var minLease = new CameraZoomLease();
  var beforeMinimum = CameraZoomMemory.Read(camera);
  var minimumBytes = bytes.ToArray();
  var afterMinimum = minLease.Apply(beforeMinimum, new()
  {
   ZoomEnabled = false,
   FovEnabled = false,
   MinDistanceEnabled = true,
   MinDistance = 0,
  });
  CameraZoomMemory.Write(camera, beforeMinimum, afterMinimum);
  Check(camera->MinDistance == 0, "Minimum zoom did not reach the native field.");
  for (int i = 0; i < bytes.Length; i++)
  {
   if (i is < 0x128 or >= 0x12c)
    Check(bytes[i] == minimumBytes[i], "Minimum-only mode modified an unrelated native field at " + i);
  }
  camera->Distance = .4f;
  camera->InterpDistance = .5f;
  camera->SavedDistance = .6f;
  var near = CameraZoomMemory.Read(camera);
  CameraZoomMemory.Write(camera, near, minLease.Restore(near));
  Check(camera->MinDistance == 1.5f && camera->MaxDistance == 20
        && camera->Distance == 1.5f && camera->InterpDistance == 1.5f && camera->SavedDistance == 1.5f,
      "Minimum zoom restore did not clamp the current, interpolated and saved distances.");

  var journey=new CameraZoomSession();
  var profile=new CameraZoomSettings {MaxDistance=70,Fov=1.1f};
  var id=new CameraZoomIdentity(1,(nint)camera,2);
  var start=CameraZoomMemory.Read(camera);
  CameraZoomMemory.Write(camera,start,journey.Update(id,start,profile));
  camera->Distance=65;camera->InterpDistance=64;camera->SavedDistance=65;
  for(int zone=0;zone<3;zone++)
  {
   var heldBytes=bytes.ToArray();
   var loading=CameraZoomMemory.Read(camera);
   CameraZoomMemory.Write(camera,loading,journey.Update(id,loading,profile,normal:false));
   Check(bytes.SequenceEqual(heldBytes),"Loading must not write any camera bytes or restore the default zoom.");
   var resumed=CameraZoomMemory.Read(camera);
   CameraZoomMemory.Write(camera,resumed,journey.Update(id,resumed,profile));
   Check(bytes.SequenceEqual(heldBytes),"Resuming an unchanged camera must not zoom or alter FOV.");
  }
  var afterTravel=CameraZoomMemory.Read(camera);
  CameraZoomMemory.Write(camera,afterTravel,journey.Restore(id,afterTravel));
  Check(camera->MaxDistance==20 && camera->Distance==20 && camera->FoV==.78f,"Disable after loading failed to restore native camera fields.");
  restored=CameraZoomMemory.Read(camera);
  var untouched=bytes.ToArray();
  try { CameraZoomMemory.Write(camera,restored,restored with {Fov=float.NaN});throw new Exception("Invalid native write accepted."); }
  catch(ArgumentException){checks++;}
  Check(bytes.SequenceEqual(untouched),"Rejected write must not touch native storage.");
 }
 finally {NativeMemory.Free(camera);}
 Console.WriteLine($"Camera native field checks passed: {checks}; allocated test storage only, no game functions invoked.");
}
