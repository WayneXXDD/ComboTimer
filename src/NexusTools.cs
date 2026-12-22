using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools(IndependentSettings cfg, IDalamudPluginInterface pi,
    IObjectTable objects, IClientState client, IGameGui gui, ICommandManager commands, IChatGui chat,
    IDataManager data, ICondition conditions, ITargetManager targets, IFateTable fates, Action changed,
    string? drDirectory, IPluginLog log, IFramework framework, IKeyState keys, FateSupportController support, FateSupportSettings submit, IGameInteropProvider interop, ISigScanner scanner, ITextureProvider textures, IContextMenu contextMenus) : IDisposable
{
    internal static readonly string[] Names = ["Auto Commence (自動確認出發)", "Auto Shop Info (物品商店資訊)",
        "Auto Discard (自動丟棄物品)", "Auto Move Gear (取出未用裝備)", "Auto Glamour Dresser (管理投影台)",
        "Leave Duty (退出副本)", "Field Entry (特殊場景進入)", "Occult Helper (新月島助手)",
        "Support Job List (輔助職業列表)", "Job Switch (切換輔助職業)"];
    private static readonly string[] Sources = ["AutoCommenceDuty","AutoShowItemNPCShopInfo","AutoDiscard",
        "AutoMoveGearsNotInSet","AutoGlamourDresser","LeaveDutyCommand","FieldEntryCommand",
        "OccultCrescentHelper","BetterMKDSupportJobList","PhantomJobSwitchCommand"];
    private readonly List<string> registered = [];
    private readonly HashSet<int> conflicts = [];
    private readonly Dalamud.Plugin.Ipc.ICallGateProvider<string,bool> gate = pi.GetIpcProvider<string,bool>("NexusHUD.Occult");
    private bool disposed;
    private long nextCheck, nextTick;
    private string status = "";
    private uint territory;
    internal void Start()
    {
        cfg.Enabled ??= [];
        cfg.Discard ??= [];
        if (cfg.Order == null || !cfg.Order.Order().SequenceEqual(Enumerable.Range(0,24).Select(i=>(byte)i)))
            cfg.Order = Enumerable.Range(0,24).Select(i=>(byte)i).ToList();
        gate.RegisterFunc(Request);
        contextMenus.OnMenuOpened+=ShopMenu;
        foreach(var cmd in new[]{"/ctoc","/ctfe","/ctleave","/ctpjob","/ctdiscard","/ctgear"})
            if(commands.AddHandler(cmd,new CommandInfo(Command){ HelpMessage = "Nexus HUD /ctoc on|off, /ctfe ocn|ocs, /ctleave, /ctpjob ID, /ctdiscard, /ctgear" }))
                registered.Add(cmd);
            else log.Warning("Nexus command unavailable: {Command}",cmd);
    }
    private void Command(string cmd,string args)
    {
        string request=cmd switch { "/ctleave" when args.Length==0 => "leave", "/ctoc" when args.Trim() is "on" or "off" => args.Trim(),
            "/ctfe" => "entry "+args.Trim().ToLowerInvariant(), "/ctpjob" => "job "+args.Trim(), _ => "" };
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
            if (!Request(request)) chat.PrintError("[Nexus HUD] 指令未執行。請確認模組開關、所在地與角色狀態。");
            else chat.Print("[Nexus HUD] 已受理 "+cmd+" "+args);
        }
    }
    internal bool Enabled(int id) => cfg.Enabled.Contains(id);
    private bool Live(int id) => Enabled(id) && !conflicts.Contains(id);
    internal string? Block(int id) => conflicts.Contains(id) ? "另一個插件已啟用相同功能或狀態不明" : null;
    private void CheckSources()
    {
        conflicts.Clear();
        hasBocchi=pi.InstalledPlugins.Any(p=>p.IsLoaded && p.InternalName.Equals("BOCCHI",StringComparison.OrdinalIgnoreCase));
        int count=pi.InstalledPlugins.Count(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        if(count==0) return;
        var query=pi.GetIpcSubscriber<string,bool?>("DailyRoutines.IsModuleEnabled");
        for(int i=0;i<Sources.Length;i++)
        {
            try { if(count>1 || DrLookup.Query(Sources[i],key=>query.InvokeFunc(key))!=false) conflicts.Add(i+32); }
            catch(Exception) { conflicts.Add(i+32); }
        }
    }
    internal void Set(int id,bool on)
    {
        if(on) { CheckSources(); if(Block(id)!=null) return; }
        if(on) cfg.Enabled.Add(id);
        else { cfg.Enabled.Remove(id); if(id==38) CancelEntry(); if(id is >=34 and <=36) ClearBatch(); }
        changed();
    }
    private bool Request(string action)
    {
        if(disposed || string.IsNullOrWhiteSpace(action)) return false;
        if(!framework.IsInFrameworkUpdateThread)
        {
            if(action is not ("on" or "off" or "ready" or "canLeave" or "commence" or "cancel")) return false;
        }
        try
        {
            switch(action)
            {
                case "on": case "off":
                    if(action=="on") CheckSources();
                    if(!IndependentRules.SetGroup(cfg.Enabled,action=="on",conflicts.Contains)) return false;
                    if(action=="off") {CancelEntry();UpdateRage(false);UpdateFace(false);dragAction=0;marks.Clear();}
                    changed();return true;
                case "ready": return Live(38) && destination==0 && awaitingZone==0;
                case "canLeave": return Live(37);
                case "commence":
                    if(!Live(32)) return false;
                    // Reserve the confirmation for BOCCHI when it owns the entry.
                    if(Environment.TickCount64<nextAccept) return true;
                    if(Available && !support.Busy) nextAccept=Environment.TickCount64+4000;
                    return false;
                case "cancel": CancelEntry(); return true;
                case "leave": return Live(37) && Leave();
                default:
                    if(action.StartsWith("entry ",StringComparison.Ordinal)) return Live(38) && Enter(action[6..]);
                    if(action.StartsWith("job ",StringComparison.Ordinal)) return Live(41) && SwitchJob(action[4..]);
                    return false;
            }
        }
        catch(Exception e){log.Error(e,"Nexus command failed");return false;}
    }
    private bool Loading => conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51] ||
        conditions[ConditionFlag.WatchingCutscene] || conditions[ConditionFlag.WatchingCutscene78];
    private bool Available => client.IsLoggedIn && !Loading && objects.LocalPlayer is { IsDead:false };
    internal void Update()
    {
        long now=Environment.TickCount64;
        if(now<nextTick)
        {
            if(destination is 1018 or 1093 && now>=nextDialog && OwnedIslandDialog()) TickEntry(now);
            return;
        }
        nextTick=now+200;
        if(rageHook!=null && (!Live(39) || !cfg.ReplaceRage || !IndependentRules.Island(client.TerritoryType) || !Available)) UpdateRage(false);
        if(faceHook!=null && (!Live(39) || !cfg.FaceRage || !IndependentRules.Island(client.TerritoryType) || !Available)) UpdateFace(false);
        CheckArrival(now);
        if(cfg.Enabled.Count==0 && destination==0 && batch==0 && marks.Count==0 && conflicts.Count==0) return;
        if(now>=nextCheck){nextCheck=now+2000;CheckSources();}
        if(gateZone!=0)
        {
            ClearBatch(); ResetFill(); dragAction=0; marks.Clear();
            CheckTravel(now);return;
        }
        if(territory!=client.TerritoryType || !Available)
        {
            territory=client.TerritoryType; if(destination!=0) CancelEntry(); ClearBatch(); ResetFill(); dragAction=0; marks.Clear();
            if(!Available) return;
        }
        UpdateRage(Live(39) && cfg.ReplaceRage && IndependentRules.Island(territory));
        UpdateFace(Live(39) && cfg.FaceRage && IndependentRules.Island(territory));
        if(Live(32) && !support.Busy) Commence(now);
        if(Live(38)) TickEntry(now); else CancelEntry();
        if(Live(39) && IndependentRules.Island(territory)) Scan(now); else marks.Clear();
        FillSlots(now);
        TickInventory(now);
    }
    internal void Draw(int id)
    {
        if(Block(id) is string reason) ImGui.TextWrapped(reason);
        if(id is >=33 and <=36) {InventoryUi(id);return;}
        ImGui.TextWrapped(id switch{
            32=>"職業符合排隊職業時自動確認出發。",
            37=>"/ctleave 退出當前任務。戰鬥中與過場中不執行。",
            38=>"/ctfe ocn 北島  /ctfe ocs 南島。其他目的地 bozja, zadnor, anemos, pagos, pyros, hydatos, diadem, island。宇宙探索 ardorum, phaenna, oizys, auxesia 僅選取可辨識的目的地。遠處需要原版 vnavmesh。無法核對目的地時請手動確認。",
            39=>"/ctoc on 或 /ctoc off 一鍵切換六個新月島相關功能。",
            40=>"在島內顯示職業列表。可調整順序。",
            _=>"/ctpjob 職業編號或名稱。僅在島內切換。"});
        if(id==38 && ImGui.Checkbox("跨區前往入口 (使用遊戲傳送費，都市傳送網需 Lifestream)",ref cfg.TravelToGate)) changed();
        if(id==38 && ImGui.Button("停止進場")) CancelEntry();
        if(id==39) {HelperUi();ImportUi();}
        if(id==40) {if(ImGui.Checkbox("拖曳技能至快捷欄 (按 Ctrl 才能取代既有技能)",ref cfg.DragActions)) changed(); Jobs();}
        if(status!="") ImGui.TextWrapped(status);
    }
    public void Dispose()
    {
        disposed=true;
        contextMenus.OnMenuOpened-=ShopMenu;
        RestoreShop();
        UpdateRage(false);
        UpdateFace(false);
        gate.UnregisterFunc();
        foreach(var cmd in registered) commands.RemoveHandler(cmd);
        CancelEntry(); nav.Dispose(); shopStop.Cancel(); shopIndex?.Dispose(); shopStop.Dispose(); ClearBatch();
    }
}
