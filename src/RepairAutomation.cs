using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe class RepairAutomation(IDataManager data, IObjectTable objects, IGameGui gui,
    IClientState client, ICondition conditions, AutoRepairSettings settings, Action<string> notify)
{
    private readonly Dictionary<uint,(uint Job,int Level,uint Grade)> metadata=[];
    private readonly List<(uint Grade,uint Item)> materials=[];
    private readonly Queue<RepairGear> queue=[];
    private RepairGear[] snapshot=[];
    private bool initialized, requested=true, bulk, npcFallback, existingRepairWindow;
    private int phase;
    private long nextCheck, nextStep, deadline;
    private nint ownedWindow, ownedRoot;
    private ushort ownedId;
    internal RepairNative? Native { get; set; }
    internal string Status { get; private set; } = "等待檢查裝備耐久度。";
    internal bool Busy => phase!=0;
    internal void RequestCheck() => requested=true;
    internal bool NeedRepair() => RoutineRules.RepairTrigger(Gear(),settings.RepairThreshold);
    private bool PlayerReady() => client.IsLoggedIn && objects.LocalPlayer is {CurrentHp:>0} && !client.IsPvPExcludingDen;
    internal bool AbleToRepair()
    {
        var ui=UIModule.Instance(); var actions=ActionManager.Instance();
        return PlayerReady() && ui!=null && ui->IsUIReady() && actions!=null &&
            !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51] &&
            !conditions[ConditionFlag.Mounted] && !conditions[(ConditionFlag)10] &&
            !conditions[ConditionFlag.Casting] && !conditions[(ConditionFlag)87] &&
            !conditions[ConditionFlag.Occupied] && !conditions[ConditionFlag.OccupiedInCutSceneEvent] &&
            !conditions[ConditionFlag.WatchingCutscene] && !conditions[ConditionFlag.WatchingCutscene78] &&
            actions->GetActionStatus(ActionType.GeneralAction,6)==0;
    }
    private List<RepairGear> Gear()
    {
        var result = new List<RepairGear>();
        var inventory = InventoryManager.Instance();
        if (inventory == null) return result;
        var container = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (container == null || !container->IsLoaded || container->Items == null || container->Size is < 0 or > 32) return result;
        for (int i = 0; i < container->Size; i++)
        {
            var item = container->GetInventorySlot(i);
            if (item == null || item->ItemId == 0 || item->IsSymbolic) continue;
            uint id = item->ItemId;
            if (!metadata.TryGetValue(id, out var info))
            {
                var row = data.GetExcelSheet<Item>()?.GetRowOrDefault(id);
                info = row is { } found ? (found.ClassJobRepair.RowId, Math.Max(1, (int)found.LevelEquip - 10), found.ItemRepair.RowId) : (0,0,0);
                metadata[id] = info;
            }
            if (info.Job == 0 || info.Grade == 0) continue;
            result.Add(new(i, id, (byte)item->Flags, item->Condition, info.Job, info.Level, info.Grade));
        }
        return result;
    }


    private (IReadOnlyList<RepairGear> Self, bool MaterialShortage) Analyze(IReadOnlyList<RepairGear> selected)
    {
        if (!initialized)
        {
            var sheet=data.GetExcelSheet<ItemRepairResource>();
            if (sheet!=null) foreach (var row in sheet)
                if (row.RowId!=0 && row.Item.RowId!=0) materials.Add((row.RowId,row.Item.RowId));
            initialized=true;
        }
        var inventory=InventoryManager.Instance(); var player=PlayerState.Instance();
        if (inventory==null || player==null) return ([],true);
        var levels=new Dictionary<uint,int>();
        foreach (uint job in selected.Select(g=>g.RepairJob).Distinct()) levels[job]=player->GetClassJobLevel((int)job,false);
        return RepairPlan.Analyze(selected,levels,materials.Select(m=>
            new RepairMaterial(m.Grade,m.Item,inventory->GetInventoryItemCount(m.Item,false,false,false))));
    }
    private static bool NpcAvailable()
    {
        var events=EventFramework.Instance();
        if (events==null) return false;
        var handler=events->GetEventHandlerById(720915);
        return handler!=null && handler->EventObjects.Count!=0;
    }
    internal void Update(long now)
    {
        if (!PlayerReady()) { if (Busy) Cancel(); return; }
        if (now<nextStep) return;
        if (!Busy)
        {
            if (!requested && now<nextCheck) return;
            requested=false; nextCheck=now+5000;
            snapshot=Gear().Where(g=>g.Condition<settings.RepairThreshold*300f).ToArray();
            if (snapshot.Length==0) { Status="目前沒有低於門檻的裝備。"; return; }
            bool npc=settings.AllowNPCRepair && NpcAvailable();
            var analysis=Analyze(snapshot);
            bulk=!analysis.MaterialShortage;
            npcFallback=npc && analysis.Self.Count<snapshot.Length;
            if (settings.PrioritizeNPCRepair && npc) { npcFallback=true; bulk=false; }
            else foreach (var item in analysis.Self) queue.Enqueue(item);
            if (queue.Count==0 && !npcFallback)
            { Status="職業等級或暗物質不足，且沒有可用的 NPC 修理服務。"; nextCheck=now+30000; return; }
            phase=1; deadline=now+60000;
            notify("[Nexus HUD] Auto Repair：裝備耐久度低於 "+settings.RepairThreshold.ToString("0.#")+"%，開始修理。");
        }
        if (now>=deadline) { Finish(now,"修理等待逾時，已停止本次流程。"); return; }
        if (phase is 1 or 2)
        {
            // As in DR/FDR, wait for a usable repair action instead of discarding work during combat.
            if (!AbleToRepair()) { Status="等待可以修理的狀態。"; nextStep=now+250; return; }
            var current=Gear();
            if (snapshot.Any(g=>!RepairPlan.SameEquipment(g,current.FirstOrDefault(c=>c.Slot==g.Slot))))
            { Finish(now,"修理期間裝備已更換，稍後重新檢查。"); return; }
            if (queue.Count!=0)
            {
                var manager=RepairManager.Instance();
                if (manager==null) return;
                if (bulk)
                {
                    if (!manager->RepairEquipped(false)) { nextStep=now+250; return; }
                    queue.Clear(); phase=3; nextStep=now+500;
                    Status="已送出整套自行修理。";
                }
                else
                {
                    var item=queue.Peek();
                    var currentItem=current.First(c=>c.Slot==item.Slot);
                    if (currentItem.Condition>=30000) { queue.Dequeue(); return; }
                    if (!manager->RepairItem(InventoryType.EquippedItems,(ushort)item.Slot,false))
                    { nextStep=now+250; return; }
                    queue.Dequeue(); phase=2; nextStep=now+3000;
                    Status="暗物質不足，依原版流程逐件修理可修復裝備。";
                }
                return;
            }
            phase=3; nextStep=now+500; return;
        }
        if (phase==3)
        {
            if (!npcFallback) { Finish(now,"自行修理流程完成。"); return; }
            if (!AbleToRepair()) { nextStep=now+250; return; }
            if (!settings.AllowNPCRepair || !NpcAvailable()) { Finish(now,"目前沒有可用的 NPC 修理服務。"); return; }
            var existing=gui.GetAddonByName<AtkUnitBase>("Repair");
            existingRepairWindow=existing!=null && existing->IsVisible;
            if (Native?.Open(objects.LocalPlayer!.EntityId)!=true) { nextStep=now+250; return; }
            phase=4; deadline=now+15000; nextStep=now+250;
            Status="正在請求附近 NPC 的修理服務。"; return;
        }
        var addon=gui.GetAddonByName<AtkUnitBase>("Repair");
        if (phase==4)
        {
            if (addon==null || !addon->IsVisible || !addon->IsReady || addon->RootNode==null) { nextStep=now+250; return; }
            if (!existingRepairWindow) { ownedWindow=(nint)addon; ownedRoot=(nint)addon->RootNode; ownedId=addon->Id; }
            phase=5;
        }
        if (phase==5)
        {
            if (addon==null || !addon->IsReady || !addon->IsVisible) { nextStep=now+250; return; }
            var agent=AgentRepair.Instance();
            if (agent==null || agent->UseSelfRepair) { nextStep=now+250; return; }
            if (!GameMain.ExecuteCommand(1602,1000)) { nextStep=now+250; return; }
            phase=6; nextStep=now+500; Status="已委託 NPC 修理裝備。"; return;
        }
        if (phase==6) Finish(now,"NPC 修理流程完成。");
    }
    private void Finish(long now, string message)
    { Cancel(); Status=message; nextCheck=now+10000; }
    internal void Cancel()
    {
        queue.Clear(); snapshot=[]; phase=0; npcFallback=bulk=existingRepairWindow=false; nextStep=0;
        if (ownedWindow!=0)
        {
            var addon=gui.GetAddonByName<AtkUnitBase>("Repair");
            if (addon!=null && (nint)addon==ownedWindow && addon->Id==ownedId && (nint)addon->RootNode==ownedRoot)
                addon->Close(true);
        }
        ownedWindow=ownedRoot=0; ownedId=0;
    }
}
