using System.Diagnostics;
using System.Threading;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class RoutineToolsController : IDisposable
{
    private readonly IDalamudPluginInterface pi;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly IKeyState keys;
    private readonly IGameGui gui;
    private readonly IAddonLifecycle lifecycle;
    private readonly IAgentLifecycle agents;
    private readonly IDutyState duty;
    private readonly IGameInteropProvider interop;
    private readonly ISigScanner scanner;
    private readonly IPluginLog log;
    private readonly RoutineToolsSettings settings;
    private readonly Action changed;
    private readonly Func<string,bool?> query;
    private readonly DrModuleState[] source=Enumerable.Repeat(DrModuleState.Unknown,5).ToArray();
    private readonly string?[] faults=new string?[5];
    private readonly RepairAutomation repair;
    private RepairNative? repairNative;
    private TalkSkipNative? talk;
    private CutsceneSkipNative? cutscene;
    private NoUiFadeNative? fade;
    private PartyFinderPageHook? pf;
    private RoutineNativeSupport? memory;
    private long sourceTime;
    private volatile bool sourceRequested=true;
    private int repairRequested;
    private bool subscribed, disposed, controlHeld;
    internal uint CurrentTerritory => client.TerritoryType;

    internal RoutineToolsController(IDalamudPluginInterface pi,IDataManager data,IClientState client,
        IObjectTable objects,ICondition conditions,IKeyState keys,IGameGui gui,IAddonLifecycle lifecycle,
        IAgentLifecycle agents,IDutyState duty,IGameInteropProvider interop,ISigScanner scanner,IPluginLog log,IChatGui chat,IToastGui toast,
        RoutineToolsSettings settings,Action changed,string? configRoot)
    {
        this.pi=pi; this.client=client; this.objects=objects; this.conditions=conditions; this.keys=keys;
        this.gui=gui; this.lifecycle=lifecycle; this.agents=agents; this.duty=duty;
        this.interop=interop; this.scanner=scanner; this.log=log; this.settings=settings; this.changed=changed;
        var gate=pi.GetIpcSubscriber<string,bool?>("DailyRoutines.IsModuleEnabled");
        query=name=>gate.InvokeFunc(name);
        repair=new(data,objects,gui,client,conditions,settings.Repair,message=>
        { try { chat.Print(message); toast.ShowNormal(message); } catch (Exception error) { log.Warning(error,"Auto Repair notification failed."); } });
        if (RoutineImport.ReadOnce(settings,configRoot)) changed();
    }
    internal bool Enabled(int feature) => settings.Enabled(feature);
    internal string? BlockReason(int feature) => source[feature] switch
    {
        DrModuleState.Active => "DR / FDR 的同名模組已啟用，Nexus 對應功能已自動關閉。",
        DrModuleState.Unknown => "無法確認 DR / FDR 的同名模組狀態，暫停此功能。",
        DrModuleState.Ambiguous => "同時載入多個 DR / FDR，無法確認同名模組狀態。",
        _ => null,
    };
    internal bool Faulted(int feature) => faults[feature] is not null;
    private bool Active(int feature) => !disposed && !sourceRequested && settings.Enabled(feature) &&
        source[feature]==DrModuleState.Clear && faults[feature] is null;
    internal string Status(int feature) => faults[feature] ?? BlockReason(feature) ??
        (!Enabled(feature) ? "此功能已關閉。" : feature switch
        {
            0 => repair.Status,
            1 => controlHeld && settings.Talk.PauseWithControl ? "按住 Ctrl，暫停自動跳對話。" :
                "已啟用，使用完整對話、字幕與排程跳過流程。",
            2 => controlHeld && settings.Cutscene.PauseWithControl ? "按住 Ctrl，暫停自動跳過場。" :
                RoutineRules.CutsceneZone(settings.Cutscene,CurrentTerritory) ? "當前區域允許自動跳過場。" : "當前區域已排除自動跳過場。",
            3 => pf?.Recognized==true ? "已套用單頁招募數量；修改後重新整理招募板。" : "等待招募板開啟或重新整理。",
            _ => "已啟用，使用完整黑／白淡入淡出攔截；實際載入仍由遊戲處理。",
        });
    internal void SetEnabled(int feature,bool enabled)
    {
        if (disposed || enabled && BlockReason(feature) is not null) return;
        settings.SetEnabled(feature,enabled); faults[feature]=null;
        Pause(feature); sourceRequested=true; changed();
    }
    internal void RequestRepair() => Interlocked.Exchange(ref repairRequested,1);
    private void Pause(int feature)
    {
        switch(feature)
        {
            case 0: if(repairNative!=null) repairNative.Active=false; break;
            case 1: if(talk!=null) talk.Active=false; break;
            case 2: if(cutscene!=null) cutscene.Active=cutscene.InputAllowed=false; break;
            case 3: pf?.Suspend(); break;
            case 4: if(fade!=null) fade.Active=false; break;
        }
    }
    private void OnPluginsChanged(IActivePluginsChangedEventArgs _)
    { sourceRequested=true; for(int i=0;i<5;i++) Pause(i); }
    private void OnTerritoryChanged(uint territory)
    {
        // Match OnZoneChanged immediately: zone-introduction playback may occur before the next framework update.
        if(cutscene!=null)
        {
            cutscene.InputAllowed=false;
            cutscene.Active=Active(2) && RoutineRules.CutsceneZone(settings.Cutscene,territory) &&
                !(controlHeld && settings.Cutscene.PauseWithControl);
        }
        RequestRepair();
        Safe(0,()=> { repair.Cancel(); repair.RequestCheck(); });
    }
    private void OnConditionChanged(ConditionFlag flag,bool value)
    {
        if(!value && flag is ConditionFlag.InCombat or ConditionFlag.BetweenAreas or ConditionFlag.BetweenAreas51
            or ConditionFlag.Gathering or ConditionFlag.Crafting) RequestRepair();
    }
    private void OnDutyRecommenced(IDutyStateEventArgs _) => RequestRepair();
    private void CheckSources()
    {
        if(!sourceRequested && sourceTime!=0 && Stopwatch.GetElapsedTime(sourceTime).TotalMilliseconds<500) return;
        sourceTime=Stopwatch.GetTimestamp();
        int loaded=pi.InstalledPlugins.Count(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        for(int i=0;i<5;i++)
        {
            bool? active=null; bool success=false;
            if(loaded==1) try { active=DrLookup.Query(RoutineRules.SourceModules[i], query); success=true; } catch { }
            source[i]=DrModuleRules.Resolve(loaded,active,success);
            if(source[i]==DrModuleState.Active && settings.Enabled(i))
            { settings.SetEnabled(i,false); changed(); }
        }
        sourceRequested=false;
    }
    internal void Update()
    {
        if(disposed) return;
        if(!subscribed)
        {
            lifecycle.RegisterListener(AddonEvent.PreSetup,"LookingForGroup",OnPfLifecycle);
            lifecycle.RegisterListener(AddonEvent.PostSetup,"LookingForGroup",OnPfLifecycle);
            lifecycle.RegisterListener(AddonEvent.PreFinalize,"LookingForGroup",OnPfLifecycle);
            pi.ActivePluginsChanged+=OnPluginsChanged; client.TerritoryChanged+=OnTerritoryChanged;
            conditions.ConditionChange+=OnConditionChanged; duty.DutyRecommenced+=OnDutyRecommenced;
            subscribed=true;
        }
        CheckSources();
        controlHeld=keys[VirtualKey.CONTROL] || keys[VirtualKey.LCONTROL] || keys[VirtualKey.RCONTROL];
        for(int i=0;i<5;i++) { int feature=i; Safe(feature,()=>Synchronize(feature)); }
        if(Active(0) && client.IsLoggedIn && objects.LocalPlayer!=null)
        {
            if(Interlocked.Exchange(ref repairRequested,0)!=0) repair.RequestCheck();
            Safe(0,()=>repair.Update(Environment.TickCount64));
        }
        else Safe(0,repair.Cancel);
    }
    private void Synchronize(int feature)
    {
        if(!Active(feature)) { Release(feature); return; }
        memory ??= new(scanner);
        switch(feature)
        {
            case 0:
                if(repairNative==null)
                {
                    repairNative=new(); repair.Native=repairNative; repairNative.Initialize(memory,interop);
                    repair.RequestCheck();
                }
                repairNative.Active=true; break;
            case 1:
                if(talk==null) { talk=new(); talk.Initialize(memory,interop); }
                talk.Active=!(controlHeld && settings.Talk.PauseWithControl); break;
            case 2:
                if(cutscene==null) { cutscene=new(agents); cutscene.Initialize(memory,interop); }
                cutscene.InputAllowed=conditions[ConditionFlag.OccupiedInCutSceneEvent] &&
                    gui.GetAddonByName<AtkUnitBase>("JournalResult")==null &&
                    gui.GetAddonByName<AtkUnitBase>("SatisfactionSupplyResult")==null;
                cutscene.Active=RoutineRules.CutsceneZone(settings.Cutscene,CurrentTerritory) &&
                    !(controlHeld && settings.Cutscene.PauseWithControl); break;
            case 3:
                pf ??=new(interop,scanner);
                pf.Publish(gui.GetAddonByName<AtkUnitBase>("LookingForGroup"),settings.PartyFinder.PageSize,true);
                break;
            case 4:
                if(fade==null) { fade=new(); fade.Initialize(memory,interop); }
                fade.Active=true; break;
        }
    }
    private void Safe(int feature,Action action)
    {
        try { action(); }
        catch(Exception error)
        {
            Pause(feature);
            if(faults[feature] is not null) return;
            faults[feature]="此功能已暫停；詳細原因已寫入紀錄，可按重試並啟用。";
            settings.SetEnabled(feature,false); changed();
            try { Release(feature); } catch(Exception cleanup) { error=new AggregateException(error,cleanup); }
            log.Error(error,"{Module} failed; other Nexus features remain available.",RoutineRules.Names[feature]);
        }
    }
    private void Release(int feature)
    {
        Pause(feature);
        switch(feature)
        {
            case 0:
                repair.Cancel(); repair.Native=null;
                if(repairNative!=null) { repairNative.Dispose(); repairNative=null; } break;
            case 1: if(talk!=null) { talk.Dispose(); talk=null; } break;
            case 2:
                if(cutscene!=null)
                {
                    if(source[2]==DrModuleState.Active) cutscene.HandoffPatch();
                    cutscene.Dispose(); cutscene=null;
                }
                break;
            case 3:
                if(pf!=null)
                {
                    if(source[3]==DrModuleState.Active) pf.Forget();
                    else pf.Restore(gui.GetAddonByName<AtkUnitBase>("LookingForGroup"));
                    pf.Dispose(); pf=null;
                }
                break;
            case 4: if(fade!=null) { fade.Dispose(); fade=null; } break;
        }
    }
    private void OnPfLifecycle(AddonEvent type,AddonArgs args)
    {
        if(pf==null) return;
        var addon=(AtkUnitBase*)args.Addon.Address;
        Safe(3,()=>
        {
            if(type==AddonEvent.PreFinalize) pf.Restore(addon);
            else if(type==AddonEvent.PreSetup) { pf.Forget(); pf.Publish(addon,settings.PartyFinder.PageSize,Active(3)); }
            else pf.Publish(addon,settings.PartyFinder.PageSize,Active(3));
        });
    }
    public void Dispose()
    {
        if(disposed) return;
        disposed=true; for(int i=0;i<5;i++) Pause(i);
        if(subscribed)
        {
            pi.ActivePluginsChanged-=OnPluginsChanged; client.TerritoryChanged-=OnTerritoryChanged;
            conditions.ConditionChange-=OnConditionChanged; duty.DutyRecommenced-=OnDutyRecommenced;
            lifecycle.UnregisterListener(OnPfLifecycle);
        }
        var errors=new List<Exception>();
        for(int i=0;i<5;i++) try { Release(i); } catch(Exception error) { errors.Add(error); }
        if(errors.Count!=0) throw new AggregateException("Routine cleanup failed.",errors);
    }
}
