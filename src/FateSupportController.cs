using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using KitAddon = FFXIVClientStructs.FFXIV.Client.UI.AddonTrade;

namespace WayneComboTimer;

internal sealed unsafe class FateSupportController : IDisposable
{
    private const uint GysahlGreens = 4868;
    private const uint CompanionQuest = 66698;
    private readonly FateSupportSettings config;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly IGameGui gui;
    private readonly IPluginLog log;
    private readonly IChatGui chat;
    private readonly IGameInteropProvider interop;
    private readonly RoutineNativeSupport memory;
    private readonly FateGame game;
    private readonly FateDutyRecovery duty;
    private readonly FateInstanceSwitch instances;
    private Hook<InventoryManager.Delegates.SendTradeRequest>? outgoingHook;
    private uint protectedPartner;
    private long protectedUntil;
    private uint incomingPartner;
    private long tradeAt;
    private bool refused;
    private bool preserveTrade;
    private bool tradeUnavailable;
    private long nextTick;
    private long nextGreens;
    private long standingSince;
    private Vector3 lastPosition;
    private uint lastZone;
    private long stuckSince;

    internal FateSupportController(FateSupportSettings config, FateGame game, IClientState client,
        IDataManager data, IObjectTable objects, ITargetManager targets, ICondition conditions, IGameGui gui,
        IPartyList party, IGameInteropProvider interop, ISigScanner scanner, IPluginLog log, IChatGui chat)
    {
        this.config = config; this.game = game; this.client = client; this.objects = objects;
        this.conditions = conditions; this.gui = gui; this.interop = interop; this.log = log; this.chat = chat;
        memory = new(scanner);
        duty = new(client, conditions, party, data, gui);
        instances = new(game, data, client, objects, targets, conditions, gui);
    }

    internal int Instance => client.IsLoggedIn ? FateInstanceSwitch.Current : 0;
    internal bool Busy => duty.Active || instances.Active;
    internal (int Duty, int Instance) Revisions => (duty.Revision, instances.Revision);
    internal string DutyStatus => duty.Status;
    internal string InstanceStatus => instances.Status;
    internal string TradeStatus => tradeUnavailable ? "目前的交易介面未就緒" : config.RefuseTrade ? "監看野外的交易請求" : "已停用";
    internal string ChocoboStatus { get; private set; } = "待命";

    internal void Update(long now)
    {
        try
        {
            if (duty.Active) duty.Update(now);
            if (instances.Active)
            {
                if (config.SwitchInstance) instances.Update(now);
                else instances.Stop("分流模組已停用");
            }
            if (now < nextTick) return;
            nextTick = now + 250;
            UpdateTradeHook();
            if (!client.IsLoggedIn || client.IsPvP || Busy || objects.LocalPlayer is not { } player ||
                conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51] ||
                conditions[ConditionFlag.BoundByDuty] || conditions[ConditionFlag.BoundByDuty56] ||
                conditions[ConditionFlag.BoundByDuty95] || !game.Outdoor(client.TerritoryType))
            {
                standingSince = 0;
                incomingPartner = 0;
                return;
            }

            if (config.RefuseTrade && outgoingHook != null) UpdateTrade(now);
            if (!config.SummonChocobo && !config.RenewGreens) return;
            if (lastZone != client.TerritoryType || Vector3.DistanceSquared(lastPosition, player.Position) > 0.025f || standingSince == 0)
                standingSince = now;
            lastZone = client.TerritoryType;
            lastPosition = player.Position;
            if (now < nextGreens || now - standingSince < 500 || player.IsDead || conditions[ConditionFlag.Mounted] ||
                conditions[ConditionFlag.Casting] || conditions[ConditionFlag.OccupiedInEvent] ||
                conditions[ConditionFlag.OccupiedInQuestEvent] || !QuestManager.IsQuestComplete(CompanionQuest)) return;
            if (!config.UseGreensOnNonCombatJobs && player.ClassJob.Value.DohDolJobIndex != -1) return;

            var state = UIState.Instance();
            var actions = ActionManager.Instance();
            if (state == null || actions == null) return;
            var buddy = state->Buddy.CompanionInfo;
            uint count = FateGame.Count(GysahlGreens);
            if (FateSupportRules.UseGreens(config.SummonChocobo, config.RenewGreens || config.SummonChocobo, buddy.TimeLeft, count, config.GreensReserve))
            {
                nextGreens = now + 4500;
                if (actions->GetActionStatus(ActionType.Item, GysahlGreens) == 0 &&
                    actions->UseAction(ActionType.Item, GysahlGreens, 0xE0000000, 65535))
                    ChocoboStatus = buddy.TimeLeft <= 0 ? "已使用野菜召喚陸行鳥" : "已使用野菜延長陪伴時間";
                return;
            }
            if (buddy.TimeLeft > 0 && config.SummonChocobo && config.ChocoboStance > 0)
            {
                uint stance = FateSupportRules.StanceAction(config.ChocoboStance);
                if (buddy.ActiveCommand != stance && actions->GetActionStatus(ActionType.BuddyAction, stance) == 0)
                {
                    actions->UseAction(ActionType.BuddyAction, stance);
                    nextGreens = now + 1600;
                }
            }
            ChocoboStatus = buddy.TimeLeft > 0 ? $"陪伴剩餘 {Math.Ceiling(buddy.TimeLeft / 60)} 分鐘" :
                count <= config.GreensReserve ? "野菜不足或已達保留數量" : "等待召喚";
        }
        catch (Exception e)
        {
            nextTick = now + 2000;
            log.Warning(e, "An outdoor FATE companion action failed.");
            if (instances.Active) instances.Stop("切線介面發生錯誤");
            if (duty.Active) duty.Stop("進退副本介面發生錯誤");
        }
    }

    private void UpdateTradeHook()
    {
        if (!config.RefuseTrade)
        {
            outgoingHook?.Dispose();
            outgoingHook = null;
            tradeUnavailable = false;
            incomingPartner = 0;
            return;
        }
        if (outgoingHook != null || tradeUnavailable) return;
        try
        {
            nint address = (nint)InventoryManager.MemberFunctionPointers.SendTradeRequest;
            nint refuse = (nint)InventoryManager.MemberFunctionPointers.RefuseTrade;
            if (!memory.IsCode(address) || !memory.IsCode(refuse)) { tradeUnavailable = true; return; }
            outgoingHook = interop.HookFromAddress<InventoryManager.Delegates.SendTradeRequest>(address, OnOutgoingTrade);
            outgoingHook.Enable();
            var visible = gui.GetAddonByName<KitAddon>("Trade");
            preserveTrade = visible != null && visible->IsVisible;
            if (preserveTrade) incomingPartner = InventoryManager.Instance() is var inv && inv != null ? inv->TradePartnerEntityId : 0;
        }
        catch (Exception e)
        {
            outgoingHook?.Dispose();
            outgoingHook = null;
            tradeUnavailable = true;
            log.Warning(e, "Could not monitor outgoing trade ownership.");
        }
    }

    private void OnOutgoingTrade(InventoryManager* inventory, uint partner)
    {
        protectedPartner = partner;
        protectedUntil = Environment.TickCount64 + 15000;
        outgoingHook!.Original(inventory, partner);
    }

    private void UpdateTrade(long now)
    {
        var inventory = InventoryManager.Instance();
        var trade = gui.GetAddonByName<KitAddon>("Trade");
        if (inventory == null || trade == null || !trade->IsReady || !trade->IsVisible)
        {
            incomingPartner = 0;
            refused = false;
            preserveTrade = false;
            return;
        }
        uint partner = inventory->TradePartnerEntityId;
        if (partner != incomingPartner)
        {
            incomingPartner = partner;
            refused = false;
            tradeAt = now + config.TradeDelayMilliseconds;
            preserveTrade = !FateSupportRules.RefuseIncomingTrade(partner, protectedPartner, now, protectedUntil);
        }
        if (preserveTrade || refused || now < tradeAt ||
            !FateSupportRules.RefuseIncomingTrade(partner, protectedPartner, now, protectedUntil)) return;
        refused = true;
        inventory->RefuseTrade();
        chat.Print("[Nexus HUD] 已拒絕收到的交易請求");
    }

    internal bool TrySwitch(int number, bool automatic, long now) =>
        config.SwitchInstance && (!automatic || config.AutoSwitchDuringFate) && !Busy &&
        instances.Start(number, automatic, now);

    internal bool TryDuty(bool automatic, long now)
    {
        if (!config.RecoverDuty || automatic && !config.AutoRecoverDuringFate || Busy || !game.Outdoor(client.TerritoryType)) return false;
        if (objects.LocalPlayer is not { IsDead: false } player || player.ClassJob.Value.DohDolJobIndex >= 0) return false;
        return duty.Start(automatic, now);
    }

    internal bool MonitorStuckCombat(bool inCombat, long now)
    {
        if (!inCombat)
        {
            stuckSince = 0;
            return false;
        }
        if (stuckSince == 0) stuckSince = now;
        if (now - stuckSince < config.StuckCombatSeconds * 1000L) return false;
        if (!TryDuty(true, now)) return false;
        stuckSince = 0;
        return true;
    }

    internal void CancelAutomatic()
    {
        stuckSince = 0;
        duty.CancelAutomatic();
        instances.CancelAutomatic();
    }

    public void Dispose()
    {
        outgoingHook?.Dispose();
        outgoingHook = null;
        if (instances.Active) instances.Stop("已卸載");
        if (duty.Active) duty.Stop("已卸載");
    }
}
