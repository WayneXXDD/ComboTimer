using Dalamud;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace WayneComboTimer;

internal sealed unsafe class CameraZoomController : IDisposable
{
    private readonly IDalamudPluginInterface pi;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly ISigScanner scanner;
    private readonly IPluginLog log;
    private readonly CameraZoomSettings settings;
    private readonly Action changed;
    private readonly Func<string,bool?> queryDr;
    private RoutineNativeSupport? memory;
    private readonly CameraZoomSession session=new();
    private long sourceAt,tickAt;
    private volatile bool sourcesRequested=true;
    private int resetRequested;
    private bool disposed,applied;
    private string? fault;
    internal string? BlockReason { get; private set; }
    internal bool Enabled => settings.Enabled;
    internal string Status => fault ?? BlockReason ?? (!settings.Enabled ? "此功能已關閉。" :
        !settings.ZoomEnabled && !settings.FovEnabled ? "鏡頭距離與 FOV 都未勾選。" :
        applied ? "已套用鏡頭設定。" : "等待一般第三人稱鏡頭；過場、第一人稱及拍照模式暫停。");

    internal CameraZoomController(IDalamudPluginInterface pi,IClientState client,IObjectTable objects,
        ICondition conditions,ISigScanner scanner,IPluginLog log,CameraZoomSettings settings,Action changed)
    {
        this.pi=pi; this.client=client; this.objects=objects; this.conditions=conditions;
        this.scanner=scanner; this.log=log; this.settings=settings; this.changed=changed;
        var subscriber=pi.GetIpcSubscriber<string,bool?>("DailyRoutines.IsModuleEnabled");
        queryDr=name=>subscriber.InvokeFunc(name);
        pi.ActivePluginsChanged+=PluginsChanged;
        client.TerritoryChanged+=TerritoryChanged;
    }
    internal void SetEnabled(bool value)
    {
        if (disposed || value && BlockReason is not null) return;
        settings.Enabled=value; fault=null;
        Interlocked.Exchange(ref resetRequested,1); Refresh(); changed();
    }
    internal void Refresh() { tickAt=0; sourcesRequested=true; }
    private void PluginsChanged(IActivePluginsChangedEventArgs _) => sourcesRequested=true;
    private void TerritoryChanged(uint _) { Interlocked.Exchange(ref resetRequested,1); tickAt=0; }
    private void Forget() { session.Forget(); applied=false; }
    private void CheckSources(long now)
    {
        if (!sourcesRequested && sourceAt!=0 && now-sourceAt<1000) return;
        sourcesRequested=false; sourceAt=now;
        var plugins=pi.InstalledPlugins.Select(p=>(Name:p.InternalName,Loaded:p.IsLoaded)).ToArray();
        string? cameraPlugin=CameraZoomRules.CameraPlugin(plugins);
        int count=plugins.Count(p=>p.Loaded && DrModuleRules.IsSource(p.Name));
        bool? drEnabled=null; bool success=false;
        if (count==1) try { drEnabled=queryDr("CustomizeSightDistance"); success=true; } catch { }
        var drState=DrModuleRules.Resolve(count,drEnabled,success);
        bool active=cameraPlugin is not null || drState==DrModuleState.Active;
        BlockReason=cameraPlugin is not null ? cameraPlugin+" 已啟用，Nexus 鏡頭功能已自動關閉。" :
            drState==DrModuleState.Active ? "DR / FDR 的自訂義視距已啟用，Nexus 鏡頭功能已自動關閉。" :
            drState is DrModuleState.Unknown or DrModuleState.Ambiguous ? "無法確認 DR / FDR 視距模組狀態，Nexus 暫停鏡頭功能。" : null;
        if (BlockReason is not null)
        {
            // Another camera owner may already have applied its values. Hand off without undoing it.
            if (active) Forget(); else Restore();
            if (active && settings.Enabled) { settings.Enabled=false; changed(); }
        }
    }
    private bool TryCamera(out Camera* camera,out CameraZoomIdentity identity,out CameraZoomState state,out bool normal)
    {
        camera=null; identity=default; state=default; normal=false;
        var manager=CameraManager.Instance();
        if (manager==null || !SafeMemory.ReadBytes((nint)manager,sizeof(CameraManager),out _)) return false;
        camera=manager->Camera;
        if (camera==null || !SafeMemory.ReadBytes((nint)camera,sizeof(Camera),out var bytes)) return false;
        long vtable=BitConverter.ToInt64(bytes,0);
        memory ??= new(scanner);
        if (vtable<0x10000) return false;
        try
        {
            long firstFunction=BitConverter.ToInt64(memory.Read((nint)vtable,8),0);
            if (!memory.IsCode(firstFunction)) return false;
        }
        catch (InvalidOperationException) { return false; }
        state=CameraZoomMemory.Read(camera);
        if (!state.Valid) return false;
        identity=new((nint)manager,(nint)camera,vtable);
        normal=CameraZoomRules.NormalView(client.IsLoggedIn,objects.LocalPlayer is not null,
            conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51],
            conditions[ConditionFlag.WatchingCutscene] || conditions[ConditionFlag.WatchingCutscene78] ||
                conditions[ConditionFlag.OccupiedInCutSceneEvent],client.IsGPosing,
            manager->ActiveCameraIndex,(int)camera->ZoomMode,camera->IsEventCameraAutoControl);
        return true;
    }
    private void Restore()
    {
        if (!session.HasLease) return;
        try
        {
            if (TryCamera(out var camera,out var identity,out var current,out _))
                CameraZoomMemory.Write(camera,current,session.Restore(identity,current));
        }
        finally { Forget(); }
    }
    internal void Update()
    {
        if (disposed) return;
        try
        {
            long now=Environment.TickCount64;
            CheckSources(now);
            if (Interlocked.Exchange(ref resetRequested,0)!=0) Restore();
            if (BlockReason is not null) return;
            if (!settings.Enabled || fault is not null || !settings.ZoomEnabled && !settings.FovEnabled) { Restore(); return; }
            if (tickAt!=0 && now-tickAt<100) return;
            tickAt=now;
            settings.Normalize();
            if (!TryCamera(out var camera,out var identity,out var current,out bool normal))
            { applied=false; return; }
            if (!normal) { Restore(); return; }
            CameraZoomMemory.Write(camera,current,session.Apply(identity,current,settings));
            applied=settings.ZoomEnabled || settings.FovEnabled;
        }
        catch (Exception error)
        {
            fault="鏡頭功能已暫停，詳細原因已寫入紀錄。可重新勾選重試。";
            settings.Enabled=false; changed();
            try { Restore(); } catch (Exception cleanup) { error=new AggregateException(error,cleanup); }
            log.Error(error,"Camera Zoom stopped; other Nexus modules remain available.");
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed=true;
        pi.ActivePluginsChanged-=PluginsChanged;
        client.TerritoryChanged-=TerritoryChanged;
        Restore();
    }
}
