using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe class FateDutyRecovery(
    IClientState client, ICondition conditions, IPartyList party, IDataManager data, IGameGui gui)
{
    private enum Step { Idle, Queued, Entering, Leaving }
    private const int LeaveDuty = 819;
    private Step step;
    private bool automatic;
    private uint fromZone;
    private uint dutyZone;
    private long deadline;
    private long nextAction;
    private long lastAutomaticAttempt;
    private bool leaveRequested;
    internal bool Active => step != Step.Idle;
    internal int Revision { get; private set; }
    internal string Status { get; private set; } = "待命";

    internal bool Start(bool duringFate, long now)
    {
        if (Active || duringFate && lastAutomaticAttempt != 0 && now - lastAutomaticAttempt < 120000) return false;
        if (duringFate) lastAutomaticAttempt = now;
        if (!client.IsLoggedIn || party.Length != 0 || client.IsPvP || IsBound() || Loading() ||
            conditions[ConditionFlag.WaitingForDuty] || conditions[ConditionFlag.WaitingForDutyFinder] ||
            data.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(FateSupportRules.RecoveryDuty) is not { } row ||
            !UIState.IsInstanceContentUnlocked(FateSupportRules.RecoveryDuty))
        {
            Status = "請確認角色單人、已解鎖伊弗利特討伐戰，且目前沒有其他排隊";
            return false;
        }

        var content = ContentsFinder.Instance();
        if (content == null || content->QueueInfo.QueueState != ContentsFinderQueueState.None) return false;
        if ((nint)ContentsFinderQueueInfo.MemberFunctionPointers.QueueDuties == 0) return false;
        fromZone = client.TerritoryType;
        dutyZone = row.TerritoryType.RowId;
        if (dutyZone == 0 || dutyZone == fromZone) return false;
        uint id = FateSupportRules.RecoveryDuty;
        var previous = (content->IsUnrestrictedParty, content->IsMinimalIL, content->IsSilenceEcho, content->IsExplorerMode,
            content->IsLevelSync, content->IsLimitedLevelingRoulette);
        try
        {
            content->IsUnrestrictedParty = true;
            content->IsMinimalIL = content->IsSilenceEcho = content->IsLevelSync = content->IsLimitedLevelingRoulette = false;
            content->IsExplorerMode = row.AllowExplorerMode;
            content->QueueInfo.QueueDuties(&id, 1);
        }
        finally
        {
            (content->IsUnrestrictedParty, content->IsMinimalIL, content->IsSilenceEcho, content->IsExplorerMode,
                content->IsLevelSync, content->IsLimitedLevelingRoulette) = previous;
        }
        automatic = duringFate;
        step = Step.Queued;
        deadline = now + 30000;
        nextAction = now + 500;
        leaveRequested = false;
        Status = "等待解除限制的單人副本確認";
        return true;
    }

    internal void Update(long now)
    {
        if (!Active) return;
        if (!client.IsLoggedIn || party.Length != 0 || now >= deadline ||
            step == Step.Queued && conditions[ConditionFlag.Unconscious])
        {
            Stop("進退副本流程已逾時或中止");
            return;
        }
        if (Loading() || now < nextAction) return;
        var manager = GameMain.Instance();
        int currentDuty = manager != null ? manager->CurrentContentFinderConditionId : 0;
        if (step == Step.Leaving && leaveRequested && currentDuty == 0 && client.TerritoryType == fromZone && !IsBound())
        {
            Revision++;
            Stop("已回到原本的野外區域");
            return;
        }

        if (currentDuty != 0)
        {
            if (step is not (Step.Entering or Step.Leaving) || currentDuty != FateSupportRules.RecoveryDuty ||
                client.TerritoryType != dutyZone)
            {
                Stop("目前的任務與本次單人副本不符");
                return;
            }
            if ((nint)GameMain.MemberFunctionPointers.ExecuteCommand == 0) return;
            step = Step.Leaving;
            leaveRequested = GameMain.ExecuteCommand(LeaveDuty) || leaveRequested;
            nextAction = now + 2500;
            Status = "退出單人副本";
            return;
        }

        if (step != Step.Queued || client.TerritoryType != fromZone) return;
        var content = ContentsFinder.Instance();
        if (content == null || content->QueueInfo.QueueState != ContentsFinderQueueState.Ready) return;
        var queue = &content->QueueInfo;
        if (!FateSupportRules.OwnsRecoveryDuty(queue->PoppedQueueEntry.Id, queue->PoppedContentIsUnrestrictedParty, party.Length == 0)) return;
        var addon = gui.GetAddonByName<AddonContentsFinderConfirm>("ContentsFinderConfirm");
        if (addon == null || !addon->IsReady || !addon->IsVisible) return;
        var confirm = addon->CommenceButton;
        if (confirm == null || !confirm->IsEnabled || confirm->OwnerNode == null) return;
        var click = confirm->OwnerNode->AtkResNode.AtkEventManager.Event;
        if (click == null) return;
        addon->ReceiveEvent(click->State.EventType, (int)click->Param, click);
        step = Step.Entering;
        deadline = now + 50000;
        nextAction = now + 1000;
        Status = "進入解除限制的單人副本";
    }

    internal void CancelAutomatic()
    {
        // Once we accept our own solo queue, let the owned exit finish.
        if (automatic && step == Step.Queued) Stop("已停止自動進副本");
    }

    internal void Stop(string status)
    {
        if (step == Step.Queued && client.IsLoggedIn)
        {
            var content = ContentsFinder.Instance();
            if (content != null && (nint)ContentsFinderQueueInfo.MemberFunctionPointers.CancelQueue != 0)
            {
                var queue = &content->QueueInfo;
                bool ours = queue->QueuedEntries[0].Id == FateSupportRules.RecoveryDuty &&
                    queue->QueuedEntries[1].Id == 0 && queue->QueuedContentRouletteId == 0;
                if (ours && queue->QueueState is ContentsFinderQueueState.Pending or ContentsFinderQueueState.Queued)
                    queue->CancelQueue();
            }
        }
        step = Step.Idle;
        Status = status;
    }

    private bool IsBound() => conditions[ConditionFlag.BoundByDuty] || conditions[ConditionFlag.BoundByDuty56] || conditions[ConditionFlag.BoundByDuty95];
    private bool Loading() => conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51];
}
