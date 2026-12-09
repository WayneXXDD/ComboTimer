using FFXIVClientStructs.FFXIV.Client.Game;

namespace WayneComboTimer;

internal static unsafe class CameraZoomMemory
{
    internal static CameraZoomState Read(Camera* camera)
    {
        if (camera==null) throw new ArgumentNullException(nameof(camera));
        return new(camera->MinDistance,camera->MaxDistance,camera->Distance,camera->InterpDistance,camera->SavedDistance,
            camera->MinFoV,camera->MaxFoV,camera->FoV);
    }
    internal static void Write(Camera* camera,CameraZoomState before,CameraZoomState after)
    {
        if (camera==null) throw new ArgumentNullException(nameof(camera));
        if (!after.Valid) throw new ArgumentException("Invalid camera update.");
        // Expand the upper limit first and reduce it last so the pair remains ordered.
        if (after.MaxDistance > before.MaxDistance) camera->MaxDistance = after.MaxDistance;
        if (after.MinDistance != before.MinDistance) camera->MinDistance = after.MinDistance;
        if (after.MaxDistance < before.MaxDistance) camera->MaxDistance = after.MaxDistance;
        if (before.Distance!=after.Distance) camera->Distance=after.Distance;
        if (before.InterpDistance!=after.InterpDistance) camera->InterpDistance=after.InterpDistance;
        if (before.SavedDistance!=after.SavedDistance) camera->SavedDistance=after.SavedDistance;
        if (before.MinFov!=after.MinFov) camera->MinFoV=after.MinFov;
        if (before.MaxFov!=after.MaxFov) camera->MaxFoV=after.MaxFov;
        if (before.Fov!=after.Fov) camera->FoV=after.Fov;
    }
}
