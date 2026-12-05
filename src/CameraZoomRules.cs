namespace WayneComboTimer;

public sealed class CameraZoomSettings
{
    public bool Enabled { get; set; }
    public bool ZoomEnabled { get; set; } = true;
    public float MaxDistance { get; set; } = 80;
    public bool FovEnabled { get; set; } = true;
    public float Fov { get; set; } = .78f;
    public void Normalize()
    {
        MaxDistance = float.IsFinite(MaxDistance) ? Math.Clamp(MaxDistance,20,100) : 80;
        Fov = float.IsFinite(Fov) ? Math.Clamp(Fov,.1f,2) : .78f;
    }
}
internal readonly record struct CameraZoomState(float MinDistance, float MaxDistance, float Distance,
    float InterpDistance, float SavedDistance, float MinFov, float MaxFov, float Fov)
{
    internal bool Valid => Finite(MinDistance,0,10000) && Finite(MaxDistance,.001f,10000) && MinDistance<=MaxDistance &&
        Finite(Distance,0,10000) && Finite(InterpDistance,0,10000) && Finite(SavedDistance,0,10000) &&
        Finite(MinFov,.001f,3.14f) && Finite(MaxFov,.001f,3.14f) && MinFov<=MaxFov && Finite(Fov,.001f,3.14f);
    private static bool Finite(float value,float min,float max) => float.IsFinite(value) && value>=min && value<=max;
}
internal sealed class CameraZoomLease
{
    private readonly ValueLease distance = new(), minFov = new(), maxFov = new(), fov = new();
    private sealed class ValueLease
    {
        private float original,last;
        private bool owned;
        internal float Apply(float current,float requested,int bound=0)
        {
            // Rebase a game reset before applying again; no old pointer or stale baseline is used.
            if (!owned || current!=last) original=current;
            owned=true;
            last=bound<0?Math.Min(original,requested):bound>0?Math.Max(original,requested):requested;
            return last;
        }
        internal float Restore(float current,out bool restored)
        {
            restored=owned && current==last;
            owned=false;
            return restored?original:current;
        }
    }
    internal CameraZoomState Apply(CameraZoomState current,CameraZoomSettings settings)
        => Plan(current,settings.ZoomEnabled,settings.MaxDistance,settings.FovEnabled,settings.Fov);
    internal CameraZoomState Restore(CameraZoomState current) => Plan(current,false,0,false,0);
    private CameraZoomState Plan(CameraZoomState current,bool zoom,float maximum,bool useFov,float requestedFov)
    {
        if (!current.Valid) throw new ArgumentException("Invalid camera values.");
        if (zoom && (!float.IsFinite(maximum) || maximum<20 || maximum>100) ||
            useFov && (!float.IsFinite(requestedFov) || requestedFov<.1f || requestedFov>2))
            throw new ArgumentException("Unsupported camera setting.");
        bool restoredDistance=false, restoredFov=false;
        float max=zoom?distance.Apply(current.MaxDistance,Math.Max(current.MinDistance,maximum)):
            distance.Restore(current.MaxDistance,out restoredDistance);
        if (max<current.MinDistance) { max=current.MaxDistance; restoredDistance=false; }
        float minF=useFov?minFov.Apply(current.MinFov,requestedFov,-1):minFov.Restore(current.MinFov,out _);
        float maxF=useFov?maxFov.Apply(current.MaxFov,requestedFov,1):maxFov.Restore(current.MaxFov,out _);
        float value=useFov?fov.Apply(current.Fov,requestedFov):fov.Restore(current.Fov,out restoredFov);
        if (minF>maxF) { minF=current.MinFov; maxF=current.MaxFov; }
        if (restoredFov && minF<=maxF) value=Math.Clamp(value,minF,maxF);
        return current with
        {
            MaxDistance=max,
            Distance=zoom||restoredDistance?Math.Min(current.Distance,max):current.Distance,
            InterpDistance=zoom||restoredDistance?Math.Min(current.InterpDistance,max):current.InterpDistance,
            SavedDistance=zoom||restoredDistance?Math.Min(current.SavedDistance,max):current.SavedDistance,
            MinFov=minF,MaxFov=maxF,Fov=value,
        };
    }
}
internal static class CameraZoomRules
{
    internal static string? CameraPlugin(IEnumerable<(string Name,bool Loaded)> plugins)
        => plugins.FirstOrDefault(p=>p.Loaded && p.Name is "Cammy" or "EasyZoomReborn" or "CameraPlugin").Name;
    internal static bool NormalView(bool loggedIn,bool localPlayer,bool betweenAreas,bool cutscene,bool gpose,
        int activeCameraIndex,int zoomMode,bool eventCamera)
        => loggedIn && localPlayer && !betweenAreas && !cutscene && !gpose &&
            activeCameraIndex==0 && zoomMode==1 && !eventCamera;
}

internal readonly record struct CameraZoomIdentity(nint Manager,nint Camera,long Vtable);
internal sealed class CameraZoomSession
{
    private CameraZoomIdentity owner;
    private CameraZoomLease? lease;
    internal bool HasLease => lease is not null;
    internal CameraZoomState Update(CameraZoomIdentity current,CameraZoomState state,CameraZoomSettings settings,bool normal=true)
    {
        // Loading and special cameras must not restore or clamp the world camera. Keep the lease
        // for disable/unload, and reacquire the current identity before applying on resume.
        if (!normal) return state;
        if (lease is not null && current!=owner) Forget();
        if (lease is null) { lease=new(); owner=current; }
        return lease.Apply(state,settings);
    }
    internal CameraZoomState Restore(CameraZoomIdentity current,CameraZoomState state)
    {
        try { return lease is not null && current==owner ? lease.Restore(state) : state; }
        finally { Forget(); }
    }
    internal void Forget() { lease=null; owner=default; }
}
