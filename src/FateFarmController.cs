using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using ClientFateState = Dalamud.Game.ClientState.Fates.FateState;

namespace WayneComboTimer;

internal sealed unsafe class FateFarmController(
    IDalamudPluginInterface pi, FateGame game, IObjectTable objects, IClientState client,
    ICondition conditions, ITargetManager targets, ICommandManager commands, IPluginLog log,
    FateFarmSettings config, FateSupportController support, FateItemSubmit itemSubmit) : IDisposable
{
    private readonly FateNavigation navigation = new(pi);
    private readonly FateBossMod bossMod = new(pi);
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string, bool?> drModule =
        pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
    private readonly Dictionary<uint, int> completed = [];
    private readonly Dictionary<uint, long> lastVisited = [];
    private readonly Dictionary<ushort, long> retryFates = [];
    private readonly List<uint> available = [];
    private readonly List<FateZoneGoal> remaining = [];
    private IReadOnlyList<uint> unlocked = [];
    private IReadOnlyList<FateZoneGoal> goals = [];
    private (string Start, string Stop) rotationCommands;
    private string bossModPreset = "";
    private FateFarmMode mode;
    private FateCombatProvider combatProvider;
    private uint territory;
    private uint singleZone;
    private uint mainZone;
    private uint subZone;
    private uint teleportingTo;
    private long nextTick;
    private long nextAction;
    private long zoneEnteredAt;
    private long teleportDeadline;
    private long lastDependencyCheck;
    private bool blockedByDr;
    private long lastProgress;
    private long noTargetSince;
    private long fateMissingSince;
    private int lastPercent;
    private int subStartCount;
    private ushort selectedFate;
    private long selectedEpoch;
    private bool participated;
    private bool didContribute;
    private bool countedFate;
    private ulong attackTarget;
    private ulong assignedTarget;
    private uint summonedZone;
    private string? stopCommand;
    private bool dependencyPresent;
    private bool ownsAutoAttack;
    private bool recoveryArmed;
    private uint pendingHandInItem;
    private uint beforeHandInCount;
    private long handInDeadline;
    private (int Duty, int Instance) supportRevisions;

    internal bool Running { get; private set; }
    internal string Status { get; private set; } = "已停止";
    internal string CurrentFateName { get; private set; } = "";
    internal uint CurrentZone => client.TerritoryType;
    internal IReadOnlyList<uint> UnlockedZones => unlocked;
    internal string ZoneName(uint id) => id == 0 ? "目前區域" : game.ZoneName(id);
    internal string ItemName(uint id) => game.ItemName(id);
    internal int CompletedIn(uint id) => completed.GetValueOrDefault(id);
    internal uint ItemCount(uint id) => client.IsLoggedIn && !Loading() ? FateGame.Count(id) : 0;
    internal bool HasPlugin(string internalName) =>
        pi.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName.Equals(internalName, StringComparison.OrdinalIgnoreCase));

    internal void RefreshUnlocked()
    {
        if (client.IsLoggedIn && objects.LocalPlayer != null && !Loading())
            unlocked = game.UnlockedOutdoorZones();
    }

    internal void Toggle()
    {
        if (Running) Stop("已手動停止");
        else Start();
    }

    internal void Start()
    {
        if (Running) return;
        if (!config.Enabled) { Status = "請先啟用 Auto FATE"; return; }
        if (!client.IsLoggedIn || objects.LocalPlayer == null || Loading() || InDuty() || !game.Outdoor(CurrentZone))
        {
            Status = "請在一般野外區域開始";
            return;
        }
        if (!game.CanUseNativeFate && (config.LevelSync || config.StartNpcFates))
        {
            Status = "目前遊戲版本的 FATE 互動未就緒";
            return;
        }
        combatProvider = config.CombatProvider;
        bossModPreset = config.BossModPreset.Trim();
        rotationCommands = config.Commands();
        if (combatProvider != FateCombatProvider.BossMod &&
            (!FateFarmRules.ValidCommand(rotationCommands.Start) || !FateFarmRules.ValidCommand(rotationCommands.Stop) ||
             string.Equals(rotationCommands.Start, rotationCommands.Stop, StringComparison.OrdinalIgnoreCase)))
        {
            Status = "請設定不同的開始和停止攻擊指令";
            return;
        }
        if (DependencyProblem() is { } problem) { Status = problem; return; }
        if (combatProvider == FateCombatProvider.BossMod && !bossMod.Exists(bossModPreset))
        {
            Status = "請在設定填入可用的 BMR 出招預設名稱";
            return;
        }

        RefreshUnlocked();
        mode = config.Mode;
        singleZone = config.SingleZone == 0 ? CurrentZone : config.SingleZone;
        mainZone = config.MainZone == 0 ? CurrentZone : config.MainZone;
        subZone = config.SubZone;
        goals = config.Preset == 0 ? config.Goals.ToArray() : FateGoals.Presets[config.Preset - 1].Goals;
        uint[] configuredZones = mode switch
        {
            FateFarmMode.SingleZone => [singleZone],
            FateFarmMode.MainSubZone when subZone != 0 && subZone != mainZone => [mainZone, subZone],
            FateFarmMode.MainSubZone => [],
            FateFarmMode.MultiZone => config.Zones.ToArray(),
            _ => goals.Select(g => g.Territory).Distinct().ToArray(),
        };
        if (configuredZones.Length == 0)
        {
            Status = "請先選擇區域或自訂目標";
            return;
        }
        uint inaccessible = configuredZones.FirstOrDefault(z => !game.Outdoor(z) || (z != CurrentZone && !unlocked.Contains(z)));
        if (inaccessible != 0)
        {
            Status = "未解鎖野外傳送點或不支援此區域: " + game.ZoneName(inaccessible);
            return;
        }
        available.Clear();
        available.AddRange(configuredZones);
        completed.Clear();
        lastVisited.Clear();
        retryFates.Clear();
        subStartCount = 0;
        territory = 0;
        summonedZone = 0;
        teleportingTo = 0;
        lastDependencyCheck = 0;
        nextTick = 0;
        nextAction = 0;
        recoveryArmed = false;
        supportRevisions = support.Revisions;
        Running = true;
        Status = "正在讀取 FATE";
    }

    internal void Update()
    {
        if (!Running) return;
        try
        {
            if (support.Busy)
            {
                ReleaseActions();
                Status = "等待分流切換或單人副本復原";
                return;
            }
            if (!config.Enabled || !client.IsLoggedIn || InDuty() || conditions[ConditionFlag.Unconscious])
            {
                Stop(!config.Enabled ? "功能已停用" : "已離開一般野外流程或角色倒地，請手動重新開始");
                return;
            }
            long now = Environment.TickCount64;
            if (supportRevisions != support.Revisions)
            {
                supportRevisions = support.Revisions;
                ReleaseActions();
                ResetFate();
                retryFates.Clear();
                zoneEnteredAt = now;
                nextAction = now + 1500;
            }
            if (now < nextTick) return;
            nextTick = now + 250;
            if (Loading() || objects.LocalPlayer is not { } player)
            {
                ReleaseActions();
                Status = "等待區域載入";
                return;
            }
            if (territory != CurrentZone)
            {
                ReleaseActions();
                if (territory != 0 && (teleportingTo == 0 || teleportingTo != CurrentZone))
                {
                    Stop("已手動換區，請重新開始");
                    return;
                }
                territory = CurrentZone;
                zoneEnteredAt = now;
                lastVisited[territory] = now;
                retryFates.Clear();
                ResetFate();
                nextAction = now + 1000;
                if (territory == subZone) subStartCount = CompletedIn(subZone);
                teleportingTo = 0;
            }
            if (!game.Outdoor(territory)) { Stop("已離開一般野外區域"); return; }
            if (now - lastDependencyCheck >= 1000 || lastDependencyCheck == 0)
            {
                lastDependencyCheck = now;
                string? problem = DependencyProblem();
                dependencyPresent = problem is null;
                if (problem != null)
                {
                    if(!blockedByDr) { Stop(problem); return; }
                    ReleaseActions();
                    ResetFate();
                    Status=problem;
                }
            }
            if (blockedByDr) return;
            if (!dependencyPresent || !navigation.Ready())
            {
                ReleaseActions();
                Status = "等待原版 vnavmesh 載入目前區域的網格";
                return;
            }
            if (teleportingTo != 0)
            {
                if (now >= teleportDeadline) Stop("傳送未完成，已停止");
                return;
            }

            var position = player.Position;
            if (selectedFate != 0)
            {
                var active = game.GetFate(selectedFate, territory);
                if (active == null || active.StartTimeEpoch != selectedEpoch && selectedEpoch != 0)
                {
                    ReleaseActions();
                    if (fateMissingSince == 0) fateMissingSince = now;
                    if (now - fateMissingSince >= 2000) ResetFate();
                    return;
                }
                fateMissingSince = 0;
                ObserveHandIn();
                if (!countedFate && FateFarmRules.IsSuccessfulCompletion(
                    active.State is ClientFateState.Ending or ClientFateState.Ended, active.Progress, participated, didContribute))
                {
                    completed[territory] = CompletedIn(territory) + 1;
                    countedFate = true;
                }
                if (active.State is ClientFateState.Ended or ClientFateState.Failed)
                {
                    ReleaseActions();
                    ResetFate();
                    zoneEnteredAt = now;
                    nextAction = now + 2500; // Let inventory and reward updates settle before choosing another zone.
                    return;
                }
                if (selectedEpoch == 0 && active.State == ClientFateState.Running) selectedEpoch = active.StartTimeEpoch;
                if (active.Progress != lastPercent) { lastPercent = active.Progress; lastProgress = now; }
                if (now - lastProgress > 120000)
                {
                    retryFates[active.FateId] = now + 60000;
                    ReleaseActions();
                    ResetFate();
                    return;
                }
                WorkFate(active, position, now);
                return;
            }

            ReleaseActions();
            if (now < nextAction || Busy() || conditions[ConditionFlag.Casting]) return;
            bool inCombat = conditions[ConditionFlag.InCombat];
            if (!inCombat) recoveryArmed = false;
            if (support.MonitorStuckCombat(inCombat && recoveryArmed, now) || inCombat) return;
            var eligible = EligibleZones();
            if (eligible.Count == 0) { Stop("所有自訂目標已完成"); return; }
            if (mode == FateFarmMode.Custom && eligible.Contains(territory) && !TryPrepareMinion(now)) return;
            var chosen = eligible.Contains(territory) ? game.ChooseFate(territory, position, config, retryFates, now) : null;
            if (chosen == null && now - zoneEnteredAt >= 12000 &&
                (mode == FateFarmMode.SingleZone && territory == singleZone ||
                 mode == FateFarmMode.MainSubZone && (territory == mainZone || territory == subZone && CompletedIn(subZone) == subStartCount))
                && support.TrySwitch(0, true, now)) return;
            uint destination = FateFarmRules.PickZone(mode, eligible, territory, chosen != null,
                CompletedIn(subZone) - subStartCount, lastVisited);
            if (destination != territory)
            {
                if (eligible.Contains(territory) && now - zoneEnteredAt < 12000)
                {
                    Status = "等待目前區域的 FATE 資料";
                    return;
                }
                if (eligible.Contains(territory) && lastVisited.TryGetValue(destination, out long visited)
                    && now - visited < 60000)
                {
                    Status = "等待新 FATE，避免重複傳送";
                    return;
                }
                if (!game.Teleport(destination)) { Stop("無法傳送至 " + game.ZoneName(destination)); return; }
                teleportingTo = destination;
                teleportDeadline = now + 35000;
                Status = "傳送至 " + game.ZoneName(destination);
                return;
            }
            if (chosen == null) { Status = "等待符合條件的新 FATE"; return; }
            selectedFate = chosen.FateId;
            selectedEpoch = chosen.StartTimeEpoch;
            CurrentFateName = chosen.Name.ToString();
            lastProgress = now;
            lastPercent = chosen.Progress;
        }
        catch (IpcError ex)
        {
            log.Warning(ex, "Auto FATE lost a vnavmesh command provider.");
            Stop("原版 vnavmesh 的尋路介面未就緒或已中斷");
        }
        catch (Exception ex)
        {
            log.Error(ex, "Auto FATE stopped after a runtime error.");
            Stop("Auto FATE 發生錯誤並已停止，詳見 Dalamud 紀錄");
        }
    }

    private void WorkFate(IFate fate, Vector3 position, long now)
    {
        var info = (FateContext*)fate.Address;
        if (info == null) return;
        if (pendingHandInItem != 0)
        {
            StopAttack();
            navigation.Stop();
            if (itemSubmit.AnyDialog || now < handInDeadline)
            {
                Status = itemSubmit.IsAvailable ? "等待 FATE 道具交付" : "等待手動交付 FATE 道具";
                return;
            }
            pendingHandInItem = 0;
        }
        if (Busy()) { ReleaseActions(); return; }
        if (fate.State == ClientFateState.Preparing)
        {
            StopAttack();
            if (game.FindNpc(info->MotivationNpc) is not { IsTargetable: true } npc)
            {
                TravelToFate(fate, position, now);
                return;
            }
            Status = "前往 FATE 開始 NPC";
            if (Approach(npc, position, 3, now) && now >= nextAction)
            {
                nextAction = now + 1800;
                game.TryStart(fate, npc);
            }
            return;
        }
        if (fate.State != ClientFateState.Running)
        {
            ReleaseActions();
            Status = "等待 FATE 開始";
            return;
        }

        if (!FateGame.Participating(fate.FateId))
        {
            StopAttack();
            if (Vector3.Distance(position, fate.Position) <= Math.Max(2, fate.Radius * .55f))
            {
                navigation.Stop();
                Status = "等待遊戲確認加入 FATE";
            }
            else TravelToFate(fate, position, now);
            return;
        }
        if (!participated)
        {
            participated = true;
            recoveryArmed = true;
            navigation.Stop();
        }
        if (conditions[ConditionFlag.Mounted] || conditions[ConditionFlag.InFlight])
        {
            Dismount(position, fate.Position, now);
            return;
        }
        var manager = FateManager.Instance();
        if (game.Level > fate.MaxLevel && (manager == null || manager->SyncedFateId != fate.FateId))
        {
            StopAttack();
            navigation.Stop();
            Status = "等待等級同步";
            if (config.LevelSync && now >= nextAction)
            {
                nextAction = now + 1500;
                game.TrySync(fate);
            }
            return;
        }

        uint itemId = FateGame.EventItem(info);
        if (itemId != 0 && config.CollectFateItems && !conditions[ConditionFlag.InCombat])
        {
            uint count = FateGame.CountEventItem(itemId);
            if ((count >= 10 || (count > 0 && (fate.Progress >= 90 || fate.TimeRemaining <= 45))) &&
                game.FindNpc(info->ObjectiveNpc) is { IsTargetable: true } recipient)
            {
                StopAttack();
                Status = "前往交付 FATE 物品";
                if (Approach(recipient, position, 3, now) && now >= nextAction && !itemSubmit.AnyDialog)
                {
                    targets.Target = recipient;
                    assignedTarget = recipient.GameObjectId;
                    if (FateGame.Interact(recipient))
                    {
                        pendingHandInItem = itemId;
                        beforeHandInCount = count;
                        handInDeadline = now + 3000;
                        nextAction = now + 1500;
                    }
                }
                return;
            }
            if (game.Closest(fate.FateId, position, pickup: true) is { } pickup)
            {
                StopAttack();
                Status = "收集 FATE 物品";
                if (Approach(pickup, position, 3, now) && now >= nextAction)
                {
                    nextAction = now + 800;
                    FateGame.Interact(pickup);
                }
                return;
            }
        }
        if (fate.Progress >= 100)
        {
            ReleaseActions();
            Status = "等待 FATE 結算";
            return;
        }

        var enemy = game.Closest(fate.FateId, position, pickup: false, attackTarget);
        if (enemy == null)
        {
            StopAttack();
            if (noTargetSince == 0) noTargetSince = now;
            if (now - noTargetSince > 3000 && Vector3.Distance(position, fate.Position) > Math.Max(3, fate.Radius * .55f))
                TravelToFate(fate, position, now, forceGround: true);
            else navigation.Stop();
            Status = "等待下一個 FATE 目標";
            return;
        }
        noTargetSince = 0;
        if (!Approach(enemy, position, config.AttackRange, now))
        {
            StopAttack();
            Status = "接近 FATE 敵人";
            return;
        }
        if (attackTarget == enemy.GameObjectId && targets.Target?.GameObjectId == attackTarget)
        {
            didContribute |= conditions[ConditionFlag.InCombat];
            return;
        }

        targets.Target = enemy;
        assignedTarget = enemy.GameObjectId;
        if (combatProvider == FateCombatProvider.BossMod)
        {
            if (!bossMod.Begin(bossModPreset))
            {
                Stop("無法啟用 BMR 預設: " + bossModPreset);
                return;
            }
        }
        else if (stopCommand is null)
        {
            if (!commands.ProcessCommand(rotationCommands.Start))
            {
                Stop("找不到開始攻擊指令: " + rotationCommands.Start);
                return;
            }
            stopCommand = rotationCommands.Stop;
        }
        ownsAutoAttack |= game.SetAutoAttack(enemy);
        attackTarget = enemy.GameObjectId;
        Status = "FATE 戰鬥中";
    }

    private void TravelToFate(IFate fate, Vector3 from, long now, bool forceGround = false)
    {
        bool travelMount = !forceGround && config.MountForTravel && Vector3.DistanceSquared(from, fate.Position) > 6400
            && !conditions[ConditionFlag.InCombat] && now >= nextAction;
        if (travelMount && !conditions[ConditionFlag.Mounted] && !conditions[ConditionFlag.Casting] && game.SetMount(true))
        {
            nextAction = now + 2500;
            Status = "召喚坐騎";
            return;
        }
        if (now < nextAction && !conditions[ConditionFlag.Mounted]) return;
        bool fly = conditions[ConditionFlag.InFlight] || (!forceGround && conditions[ConditionFlag.Mounted] && game.CanFly(territory));
        navigation.Travel(from, fate.Position, fly, now);
        Status = "前往 FATE";
    }

    private bool Approach(IGameObject target, Vector3 from, float range, long now)
    {
        if (conditions[ConditionFlag.Mounted] || conditions[ConditionFlag.InFlight])
        {
            Dismount(from, target.Position, now);
            return false;
        }
        if (FateGame.DistanceTo(target, from) <= range) { navigation.Stop(); return true; }
        var direction = from - target.Position;
        direction.Y = 0;
        var goal = direction.LengthSquared() > .01f
            ? target.Position + Vector3.Normalize(direction) * Math.Max(0, target.HitboxRadius + range - 1)
            : target.Position;
        navigation.Travel(from, goal, false, now);
        return false;
    }

    private void Dismount(Vector3 position, Vector3 destination, long now)
    {
        if (conditions[ConditionFlag.InFlight] && !FateGame.CanAirDismount())
        {
            navigation.Travel(position, destination, true, now, land: true);
            Status = "尋找 FATE 附近可降落的位置";
            return;
        }
        navigation.Stop();
        Status = "等待下坐騎";
        if (now < nextAction) return;
        nextAction = now + 1200;
        game.SetMount(false);
    }

    private IReadOnlyList<uint> EligibleZones()
    {
        if (mode != FateFarmMode.Custom) return available;
        remaining.Clear();
        foreach (var goal in goals)
            if (!FateGoals.Reached(goal, FateGame.Count(goal.ItemId), CompletedIn(goal.Territory)))
                remaining.Add(goal);
        return remaining.Select(g => g.Territory).Distinct().ToArray();
    }

    private bool TryPrepareMinion(long now)
    {
        if (summonedZone == territory) return true;
        uint minion = remaining.FirstOrDefault(g => g.Territory == territory && g.MinionId != 0)?.MinionId ?? 0;
        if (minion == 0) return true;
        if (!game.SummonMinion(minion))
        {
            Stop("無法召喚此目標需要的妖怪手錶寵物，請確認已解鎖且能召喚");
            return false;
        }
        summonedZone = territory;
        nextAction = now + 1400;
        return false;
    }

    private string? DependencyProblem()
    {
        blockedByDr=false;
        if (!HasPlugin("vnavmesh")) return "缺少或未啟用原版 vnavmesh";
        int sources=pi.InstalledPlugins.Count(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        blockedByDr=sources>1;
        if(sources>1) return "DR 和 FDR 同時載入，請只保留一個";
        if(sources==1)
        {
            var active=DrLookup.Query("AutoFate",key=>drModule.InvokeFunc(key));
            blockedByDr=active!=false;
            if(active==true)return "請先停用 DR / FDR 內的 Auto FATE 模組";
            if(active==null)return "DR / FDR 未回報 Auto FATE 狀態，請稍後重試";
        }
        if (combatProvider == FateCombatProvider.RotationSolver && !HasPlugin("RotationSolver"))
            return "缺少或未啟用 Rotation Solver Reborn";
        if (combatProvider == FateCombatProvider.Wrath && !HasPlugin("WrathCombo"))
            return "缺少或未啟用 Wrath Combo";
        if (combatProvider == FateCombatProvider.BossMod && !HasPlugin("BossModReborn"))
            return "缺少或未啟用 BossMod Reborn";
        return null;
    }

    private bool Loading() => conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51];
    private bool InDuty() => client.IsPvP || conditions[ConditionFlag.BoundByDuty]
        || conditions[ConditionFlag.BoundByDuty56] || conditions[ConditionFlag.BoundByDuty95];
    private bool Busy() => conditions[ConditionFlag.OccupiedInEvent] || conditions[ConditionFlag.OccupiedInQuestEvent]
        || conditions[ConditionFlag.WatchingCutscene];

    private void ReleaseActions()
    {
        try { navigation.Stop(); }
        finally
        {
            try { StopAttack(); }
            finally
            {
                if (assignedTarget != 0 && targets.Target?.GameObjectId == assignedTarget) targets.Target = null;
                assignedTarget = 0;
            }
        }
    }

    private void ObserveHandIn()
    {
        if (pendingHandInItem != 0 && FateGame.CountEventItem(pendingHandInItem) < beforeHandInCount)
            didContribute = true;
    }

    private void StopAttack()
    {
        if (ownsAutoAttack)
        {
            ownsAutoAttack = false;
            game.SetAutoAttack(null);
        }
        bossMod.End();
        if (stopCommand is { } command)
        {
            stopCommand = null;
            if (!commands.ProcessCommand(command)) log.Warning("Auto FATE could not dispatch stop command {Command}.", command);
        }
        attackTarget = 0;
    }

    private void ResetFate()
    {
        CurrentFateName = "";
        selectedFate = 0;
        selectedEpoch = 0;
        participated = false;
        didContribute = false;
        countedFate = false;
        pendingHandInItem = 0;
        noTargetSince = 0;
        fateMissingSince = 0;
    }

    internal void Stop(string reason = "已停止")
    {
        Running = false;
        recoveryArmed = false;
        support.CancelAutomatic();
        try { ReleaseActions(); }
        catch (Exception ex) { log.Warning(ex, "Auto FATE cleanup could not finish."); }
        finally { ResetFate(); teleportingTo = 0; Status = reason; }
    }

    public void Dispose() => Stop();
}
