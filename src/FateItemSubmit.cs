using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GameAddon = Lumina.Excel.Sheets.Addon;

namespace WayneComboTimer;

internal sealed unsafe class FateItemSubmit(
    FateSupportSettings config, IGameGui gui, IDataManager data, IClientState client, ICondition conditions,
    IKeyState keys, IDalamudPluginInterface pi, IPluginLog log)
{
    private readonly ICallGateSubscriber<string, bool?> drModule = pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
    private readonly RequestSlot[] slots = new RequestSlot[ItemSubmissionRules.MaxSlots];
    private readonly RequestOption[] options = new RequestOption[ItemSubmissionRules.MaxOptions];
    private static readonly uint[] HqPromptIds = [5450, 11514, 102434];

    private nint requestAddress;
    private ushort requestId;
    private int requestSignature;
    private int selectedSlot = -1;
    private long nextStep;
    private long reopenAt;
    private long confirmationUntil;
    private long nextConflictCheck;
    private bool confirming;
    private bool submitted;
    private bool sourceConflict;
    private bool sourceUnknown;
    private bool pausedByUser;
    private bool newForm;
    private HashSet<string>? hqPrompts;

    internal string Status { get; private set; } = "等待交付視窗";
    internal bool IsAvailable => config.SubmitItems && !sourceConflict;
    internal bool AnyDialog => Visible("Request") || Visible("ContextIconMenu") || Visible("SelectString") ||
        Visible("SelectYesno") || Visible("Talk");

    internal void OnRequestOpened(AddonEvent _, AddonArgs __) => newForm = true;

    internal void Update(long now)
    {
        if (newForm)
        {
            newForm = false;
            pausedByUser = false;
            Reset();
        }
        if (!config.SubmitItems)
        {
            if (requestAddress != 0 || confirmationUntil != 0 || sourceConflict) Reset();
            Status = "已停用";
            sourceConflict = false;
            pausedByUser = false;
            nextConflictCheck = 0;
            return;
        }
        if (now < nextStep) return;
        nextStep = now + 250;
        try
        {
            if (!client.IsLoggedIn || conditions[ConditionFlag.BetweenAreas] ||
                conditions[ConditionFlag.BetweenAreas51] || conditions[ConditionFlag.Unconscious])
            {
                Reset();
                return;
            }
            if (now >= nextConflictCheck)
            {
                nextConflictCheck = now + 1000;
                sourceConflict = IsDrActive();
            }
            if (sourceConflict)
            {
                Reset();
                Status = sourceUnknown ? "無法確認 DR / FDR 自動交付狀態，將自動重試" : "DR / FDR 已啟用同名模組";
                return;
            }
            if (keys[VirtualKey.SHIFT])
            {
                Reset();
                if (Visible("Request")) pausedByUser = true;
                Status = "已手動暫停這筆交付";
                return;
            }

            var request = gui.GetAddonByName<AddonRequest>("Request");
            bool requestVisible = request != null && request->IsVisible;
            if (pausedByUser)
            {
                if (requestVisible) return;
                pausedByUser = false;
            }
            if (requestVisible && requestAddress != 0 && ((nint)request != requestAddress || request->Id != requestId))
                Reset();

            if (WatchConfirmation(now)) return;
            if (!requestVisible)
            {
                Reset();
                Status = "等待交付視窗";
                return;
            }
            if (!request->IsReady) return;
            TickRequest(request, now);
        }
        catch (Exception error)
        {
            Reset();
            Status = "交付介面發生錯誤，請重新開啟視窗";
            pausedByUser = true;
            nextStep = now + 1500;
            log.Warning(error, "Auto Item Submit could not read or operate the Request add-on.");
        }
    }

    private void TickRequest(AddonRequest* request, long now)
    {
        var state = UIState.Instance();
        var inventory = InventoryManager.Instance();
        var agent = AgentNpcTrade.Instance();
        int count = request->EntryCount;
        if (agent == null || state == null || inventory == null || count is < 1 or > ItemSubmissionRules.MaxSlots ||
            !agent->IsAgentActive() || (agent->AddonId != 0 && agent->AddonId != request->Id) ||
            state->NpcTrade.Requests.Count != count) return;

        var handIn = inventory->GetInventoryContainer(InventoryType.HandIn);
        if (handIn == null || handIn->Size < count) return;
        HashCode signature = new();
        for (int i = 0; i < count; i++)
        {
            ref var wants = ref state->NpcTrade.Requests.Items[i];
            if (wants.ItemId == 0) return;
            var staged = handIn->GetInventorySlot(i);
            slots[i] = new(wants.ItemId, staged == null ? 0 : staged->ItemId,
                staged == null ? 0 : staged->GetQuantity());
            signature.Add(wants.ItemId);
            signature.Add(wants.RequiredQuantity);
            signature.Add(wants.WantHQ);
            signature.Add(wants.WantCollectible);
            signature.Add(wants.MinCollectibility);
        }
        int fingerprint = signature.ToHashCode();
        if (requestAddress != (nint)request || requestId != request->Id || requestSignature != fingerprint)
        {
            Reset();
            requestAddress = (nint)request;
            requestId = request->Id;
            requestSignature = fingerprint;
        }
        if (submitted) return;

        int missing = ItemSubmissionRules.NextUnfilled(slots.AsSpan(0, count));
        var context = gui.GetAddonByName<AtkUnitBase>("ContextIconMenu");
        bool menuVisible = context != null && context->IsVisible;
        if (missing < 0)
        {
            if (menuVisible) return;
            Status = "已選齊所有欄位，等待交付按鈕";
            if (Click(&request->AtkUnitBase, request->HandOverButton))
            {
                AllowConfirmation(now);
                submitted = true;
                Status = "已送出交付";
            }
            return;
        }

        if (!menuVisible)
        {
            if (now < reopenAt) return;
            selectedSlot = missing;
            OpenSlot(agent, missing);
            reopenAt = now + 1800;
            Status = $"等待第 {missing + 1} / {count} 欄的物品選單";
            return;
        }
        // Only use a menu opened by this module for the exact still-missing row.
        if (!context->IsReady || selectedSlot != missing || agent->SelectedTurnInSlot != missing) return;
        int available = agent->SelectedTurnInSlotItemOptions;
        if (available is < 1 or > ItemSubmissionRules.MaxOptions) return;
        for (int i = 0; i < available; i++)
        {
            var item = agent->SelectedTurnInSlotItemOptionValues[i].Value;
            options[i] = item == null ? default : new(item->ItemId, item->GetItemId(),
                item->GetQuantity(), item->IsHighQuality());
        }

        ref var requirement = ref state->NpcTrade.Requests.Items[missing];
        uint choice = ItemSubmissionRules.ChooseItem(options.AsSpan(0, available), requirement.ItemId,
            requirement.WantHQ, config.SubmitHighQuality);
        if (choice == 0)
        {
            Status = $"第 {missing + 1} / {count} 欄沒有符合條件的可用物品";
            return;
        }
        AllowConfirmation(now);
        SelectItem(agent, choice);
        selectedSlot = -1;
        reopenAt = now + 900;
        Status = $"已選擇第 {missing + 1} / {count} 欄";
    }

    private void AllowConfirmation(long now)
    {
        confirmationUntil = now + 3500;
        confirming = false;
    }

    private bool WatchConfirmation(long now)
    {
        var yesno = gui.GetAddonByName<AddonSelectYesno>("SelectYesno");
        if (yesno == null || !yesno->IsVisible)
        {
            if (confirming || confirmationUntil <= now) confirmationUntil = 0;
            confirming = false;
            return false;
        }
        if (!yesno->IsReady || confirming || !config.SubmitHighQuality || now >= confirmationUntil ||
            yesno->PromptText == null) return true;
        hqPrompts ??= HqPromptIds.Select(id => data.GetExcelSheet<GameAddon>().GetRowOrDefault(id)?.Text.ToString())
            .OfType<string>().Where(text => text.Length != 0).ToHashSet(StringComparer.Ordinal);
        if (ItemSubmissionRules.CanConfirmHq(config.SubmitHighQuality, now < confirmationUntil,
            hqPrompts.Contains(yesno->PromptText->NodeText.ToString())) &&
            Click(&yesno->AtkUnitBase, yesno->YesButton))
            confirming = true;
        return true;
    }

    private bool IsDrActive()
    {
        int count=pi.InstalledPlugins.Count(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        bool? active=count==0 ? false : count==1 ? DrLookup.Cached("AutoRequestItemSubmit",key=>drModule.InvokeFunc(key)) : null;
        sourceUnknown=active is null;
        return active!=false;
    }

    private static void OpenSlot(AgentNpcTrade* agent, int slot)
    {
        AtkValue* values = stackalloc AtkValue[4];
        values[0] = values[1] = values[2] = values[3] = default;
        values[0].SetInt(2);
        values[1].SetInt(slot);
        values[2].SetInt(0);
        values[3].SetInt(0);
        AtkValue result = default;
        agent->ReceiveEvent(&result, values, 4, 0);
    }

    private static void SelectItem(AgentNpcTrade* agent, uint item)
    {
        AtkValue* values = stackalloc AtkValue[5];
        values[0] = values[1] = values[2] = values[3] = values[4] = default;
        values[0].SetInt(0);
        values[1].SetInt(0);
        values[2].SetUInt(item);
        values[3].SetUInt(0);
        values[4].SetInt(0);
        AtkValue result = default;
        agent->ReceiveEvent(&result, values, 5, 1);
    }

    private static bool Click(AtkUnitBase* addon, AtkComponentButton* button)
    {
        if (button == null || !button->IsEnabled || button->OwnerNode == null) return false;
        var click = button->OwnerNode->AtkResNode.AtkEventManager.Event;
        if (click == null) return false;
        addon->ReceiveEvent(click->State.EventType, (int)click->Param, click);
        return true;
    }

    private bool Visible(string name)
    {
        var addon = gui.GetAddonByName<AtkUnitBase>(name);
        return addon != null && addon->IsVisible;
    }

    private void Reset()
    {
        requestAddress = 0;
        requestId = 0;
        requestSignature = 0;
        selectedSlot = -1;
        reopenAt = 0;
        confirmationUntil = 0;
        submitted = false;
        confirming = false;
    }
}
