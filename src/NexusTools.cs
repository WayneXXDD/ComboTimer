using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools(IndependentSettings cfg, IDalamudPluginInterface pi,
    IObjectTable objects, IClientState client, IGameGui gui, ICommandManager commands, IChatGui chat,
    IDataManager data, ICondition conditions, Action changed, IPluginLog log, IFramework framework,
    FateSupportController support, IContextMenu contextMenus) : IDisposable
{
    internal Action<int>? OpenToolsPage;
    internal static readonly string[] Names = ["Auto Shop Info (物品商店資訊)",
        "Auto Discard (自動丟棄物品)", "Auto Move Gear (取出未用裝備)", "Auto Glamour Dresser (管理投影台)"];
    private static readonly string[] Sources = ["AutoShowItemNPCShopInfo","AutoDiscard","AutoMoveGearsNotInSet","AutoGlamourDresser"];
    private readonly List<string> registered = [];
    private readonly Dictionary<int,string> conflicts = [];
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string,bool?> dr=pi.GetIpcSubscriber<string,bool?>("DailyRoutines.IsModuleEnabled");
    private bool disposed;
    private long nextCheck,nextTick;
    private uint territory;
    internal void Start()
    {
        cfg.Enabled ??= [];
        cfg.Discard ??= [];
        CheckSources();
        nextCheck=Environment.TickCount64+1000;
        contextMenus.OnMenuOpened+=ShopMenu;
        foreach(var cmd in new[]{"/ctdiscard","/ctgear"})
            if(commands.AddHandler(cmd,new CommandInfo(Command){HelpMessage="Nexus HUD /ctdiscard, /ctgear"})) registered.Add(cmd);
            else log.Warning("Nexus command unavailable: {Command}",cmd);
    }
    private void Command(string cmd,string args)
    {
        if(!framework.IsInFrameworkUpdateThread)
        {
            _=framework.RunOnFrameworkThread(()=>{ if(!disposed) Dispatch(); });
            return;
        }
        Dispatch();
        void Dispatch()
        {
            if(cmd is "/ctgear" or "/ctdiscard")
            {
                if(running || args.Trim().Length!=0){chat.PrintError("[Nexus HUD] 正在執行其他操作或參數無效。");return;}
                int page=cmd=="/ctgear"?35:34;
                OpenToolsPage?.Invoke(page);
                Prepare(page);
                return;
            }
        }
    }
    internal bool Enabled(int id) => cfg.Enabled.Contains(id);
    private bool Live(int id) => Enabled(id) && !conflicts.ContainsKey(id);
    internal string? Block(int id) => conflicts.GetValueOrDefault(id);
    private string? Conflict(string name,int count)
    {
        if(count==0) return null;
        if(count>1) return "DR 和 FDR 同時載入，請只保留一個";
        try
        {
            return DrLookup.Cached(name,key=>dr.InvokeFunc(key)) switch {
                true=>"DR / FDR 已啟用此模組，請先關閉對應功能",
                false=>null,
                null=>"DR / FDR 尚未回報模組狀態，將自動重試"
            };
        }
        catch(Exception){return "DR / FDR 查詢失敗，將自動重試";}
    }
    private int SourceCount()=>pi.InstalledPlugins.Count(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
    private void CheckSources()
    {
        conflicts.Clear();
        int count=SourceCount();
        for(int i=0;i<Sources.Length;i++)
            if(Conflict(Sources[i],count) is string reason) conflicts[i+33]=reason;
    }
    internal void Set(int id,bool on)
    {
        if(id is <33 or >36) return;
        if(on) {CheckSources();if(Block(id)!=null)return;cfg.Enabled.Add(id);}
        else {cfg.Enabled.Remove(id);if(id>=34)ClearBatch();}
        changed();
    }
    private bool Combat => conditions[ConditionFlag.InCombat];
    private bool Bound => conditions[ConditionFlag.BoundByDuty] || conditions[ConditionFlag.BoundByDuty56] || conditions[ConditionFlag.BoundByDuty95];
    private bool Visible(string name)
    {
        var a=gui.GetAddonByName<FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase>(name);
        return a!=null && a->IsReady && a->IsVisible;
    }
    private bool Loading => conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51] ||
        conditions[ConditionFlag.WatchingCutscene] || conditions[ConditionFlag.WatchingCutscene78];
    private bool Available => client.IsLoggedIn && !Loading && objects.LocalPlayer is { IsDead:false };
    internal void RefreshSource() => nextCheck=nextTick=0;
    internal void Update()
    {
        long now=Environment.TickCount64;
        if(now<nextTick)return;
        nextTick=now+200;
        if(now>=nextCheck){nextCheck=now+1000;CheckSources();}
        var zone = client.TerritoryType;
        if(territory != zone)
        {
            territory = zone;
            ClearBatch();
            ResetFill();
        }
        // Keep zone and conflict tracking live even when there is no inventory work.
        if(batch == 0 && convertOwner == 0 && !(cfg.FillSets && Live(36))) return;
        if(!Available)
        {
            ClearBatch();
            ResetFill();
            return;
        }
        FillSlots(now);
        TickInventory(now);
    }
    internal void Overlay()
    {
        if(!indexed && !shopFailed && Live(33) && Available)
        {
            try { AdvanceShopIndex(); }
            catch(Exception ex) {shopFailed=true;log.Warning(ex,"Shop index unavailable");}
        }
    }
    internal void Draw(int id)
    {
        if(Block(id) is string reason) ImGui.TextWrapped(reason);
        InventoryUi(id);
    }
    public void Dispose()
    {
        disposed=true;
        contextMenus.OnMenuOpened-=ShopMenu;
        RestoreShop();
        foreach(var cmd in registered) commands.RemoveHandler(cmd);
        shopStop.Cancel(); shopIndex?.Dispose(); shopStop.Dispose(); ClearBatch();
    }
}
