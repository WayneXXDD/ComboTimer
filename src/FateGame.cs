using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using ClientFateState = Dalamud.Game.ClientState.Fates.FateState;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace WayneComboTimer;

internal sealed unsafe class FateGame(IDataManager data, IObjectTable objects, IPlayerState player, IFateTable fates)
{
    // Client commands used by the native FATE UI. Use only with a matching live context.
    private const int StartFateCommand = 809;
    private const int SyncFateLevelCommand = 813;
    private const int AutoAttackCommand = 2;
    private const int DismountCommand = 101;
    private const int SummonMinionCommand = 102;
    private const int InvalidEntityId = unchecked((int)0xE0000000);
    private const uint MountRouletteAction = 9;

    internal bool CanUseNativeFate => (nint)GameMain.MemberFunctionPointers.ExecuteCommand != 0;
    internal int Level => player.Level;
    internal bool Outdoor(uint territory) => data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory) is { } row
        && row.ContentFinderCondition.RowId == 0 && row.Mount && row.PlaceName.RowId != 0;
    internal bool CanFly(uint territory)
    {
        var state = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
        if (state == null || data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory) is not { } row) return false;
        uint currents = row.AetherCurrentCompFlgSet.RowId;
        return currents != 0 && state->IsAetherCurrentZoneComplete(currents);
    }

    internal static bool CanAirDismount()
    {
        var ui = UIState.Instance();
        FFXIVClientStructs.FFXIV.Common.Math.Vector3 position = default;
        return ui != null && ui->GetIsAirDismountable(&position);
    }
    internal string ZoneName(uint territory) =>
        data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.PlaceName.ValueNullable?.Name.ToString() ?? territory.ToString();
    internal string ItemName(uint id) => data.GetExcelSheet<Item>().GetRowOrDefault(id)?.Name.ToString() ?? id.ToString();

    internal IFate? GetFate(ushort id, uint territory)
    {
        foreach (IFate f in fates)
            if (fates.IsValid(f) && f.FateId == id && f.TerritoryType.RowId == territory) return f;
        return null;
    }

    internal IFate? ChooseFate(uint territory, Vector3 position, FateFarmSettings settings, IReadOnlyDictionary<ushort, long> blocked, long now)
    {
        IFate? best = null;
        float score = float.NegativeInfinity;
        foreach (IFate fate in fates)
        {
            if (!fates.IsValid(fate) || fate.TerritoryType.RowId != territory || fate.FateId == 0 || fate.Radius <= 0 ||
                blocked.GetValueOrDefault(fate.FateId) > now || settings.ExcludedFates.Contains(fate.FateId) ||
                fate.Level > Level + 8) continue;
            var info = (FateContext*)fate.Address;
            if (info == null || (!settings.CollectFateItems && EventItem(info) != 0)) continue;
            bool preparing = fate.State == ClientFateState.Preparing && settings.StartNpcFates && ValidNpcId(info->MotivationNpc);
            if (!preparing && (fate.State != ClientFateState.Running || fate.TimeRemaining < 20 || fate.Progress >= 100)) continue;

            float rank = (settings.PreferBonus && fate.HasBonus ? 1200 : 0) + fate.Progress * 3
                - Vector3.Distance(position, fate.Position) - (preparing ? 100 : 0);
            if (rank <= score) continue;
            score = rank;
            best = fate;
        }
        return best;
    }

    internal static bool Participating(ushort id)
    {
        var manager = FateManager.Instance();
        return manager != null && manager->CurrentFate != null && manager->CurrentFate->FateId == id
            && manager->CurrentFate->State == FFXIVClientStructs.FFXIV.Client.Game.Fate.FateState.Running;
    }

    internal bool TrySync(IFate fate)
    {
        if (Level <= fate.MaxLevel) return true;
        var manager = FateManager.Instance();
        if (manager == null || !Participating(fate.FateId)) return false;
        if (manager->SyncedFateId == fate.FateId) return true;
        if (CanUseNativeFate) GameMain.ExecuteCommand(SyncFateLevelCommand, fate.FateId, 1);
        return false;
    }

    internal bool TryStart(IFate fate, IGameObject npc)
    {
        var info = (FateContext*)fate.Address;
        return info != null && info->MotivationNpc == npc.EntityId && ValidNpcId(info->MotivationNpc) &&
            CanUseNativeFate && GameMain.ExecuteCommand(StartFateCommand, fate.FateId, unchecked((int)npc.EntityId));
    }

    internal static bool ValidNpcId(uint id) => id is not (0 or 0xE0000000);
    internal static uint EventItem(FateContext* info) => info->EventItem;
    internal IGameObject? FindNpc(uint id) => ValidNpcId(id) ? objects.SearchByEntityId(id) : null;

    internal IGameObject? Closest(ushort fateId, Vector3 from, bool pickup, ulong preferred = 0)
    {
        IGameObject? best = null;
        float distance = float.PositiveInfinity;
        foreach (IGameObject obj in objects)
        {
            if (!obj.IsTargetable || obj.Address == 0 || ((GameObject*)obj.Address)->FateId != fateId) continue;
            if (pickup ? obj.ObjectKind != ObjectKind.EventObj :
                obj is not IBattleNpc { CurrentHp: > 0 } mob || (mob.StatusFlags & StatusFlags.Hostile) == 0) continue;
            if (preferred != 0 && obj.GameObjectId == preferred) return obj;
            float candidate = Vector3.DistanceSquared(from, obj.Position);
            if (candidate >= distance) continue;
            best = obj;
            distance = candidate;
        }
        return best;
    }

    internal static float DistanceTo(IGameObject obj, Vector3 from) =>
        Math.Max(0, Vector3.Distance(from, obj.Position) - obj.HitboxRadius);

    internal static bool Interact(IGameObject obj)
    {
        var targetSystem = TargetSystem.Instance();
        if (targetSystem == null || obj.Address == 0 || !obj.IsTargetable) return false;
        targetSystem->InteractWithObject((GameObject*)obj.Address, checkLineOfSight: true);
        return true;
    }

    internal static uint Count(uint id)
    {
        if (id == 0 || InventoryManager.Instance() == null) return 0;
        return (uint)Math.Max(0, InventoryManager.Instance()->GetInventoryItemCount(id));
    }

    internal static uint CountEventItem(uint id)
    {
        var inventory = InventoryManager.Instance();
        if (id == 0 || inventory == null) return 0;
        var keyItems = inventory->GetInventoryContainer(InventoryType.KeyItems);
        if (keyItems == null || !keyItems->IsLoaded) return 0;
        uint count = 0;
        for (int i = 0; i < keyItems->Size; i++)
        {
            var slot = keyItems->GetInventorySlot(i);
            if (slot != null && slot->GetItemId() == id) count += (uint)Math.Max(0, slot->GetQuantity());
        }
        return count;
    }

    internal IReadOnlyList<uint> UnlockedOutdoorZones()
    {
        var teleport = Telepo.Instance();
        if (teleport == null) return [];
        var list = teleport->UpdateAetheryteList();
        if (list == null) return [];
        var values = new HashSet<uint>();
        foreach (var entry in *list)
            if (entry.SubIndex == 0 && entry.Ward == 0 && entry.AetheryteId != 0 && Outdoor(entry.TerritoryId))
                values.Add(entry.TerritoryId);
        return values.OrderBy(ZoneName, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal bool Teleport(uint territory)
    {
        if (!Outdoor(territory)) return false;
        var teleport = Telepo.Instance();
        if (teleport == null || teleport->ActiveTeleportRequest) return false;
        var list = teleport->UpdateAetheryteList();
        if (list == null) return false;
        uint destination = 0;
        uint best = uint.MaxValue;
        foreach (var entry in *list)
        {
            if (entry.TerritoryId != territory || entry.SubIndex != 0 || entry.Ward != 0 || entry.AetheryteId == 0 || entry.GilCost >= best) continue;
            destination = entry.AetheryteId;
            best = entry.GilCost;
        }
        return destination != 0 && teleport->Teleport(destination, 0);
    }

    internal bool SetMount(bool mounted) => mounted
        ? ActionManager.Instance() != null && ActionManager.Instance()->UseAction(ActionType.GeneralAction, MountRouletteAction)
        : CanUseNativeFate && GameMain.ExecuteCommand(DismountCommand);

    internal bool SetAutoAttack(IGameObject? target)
        => CanUseNativeFate && GameMain.ExecuteCommand(AutoAttackCommand, target == null ? 0 : 1,
            target == null ? InvalidEntityId : unchecked((int)target.EntityId));

    internal bool SummonMinion(uint rowId)
    {
        var row = data.GetExcelSheet<Companion>().GetRowOrDefault(rowId);
        var native = UIState.Instance();
        return row.HasValue && native != null && native->IsCompanionUnlocked(rowId) &&
            CanUseNativeFate && GameMain.ExecuteCommand(SummonMinionCommand, unchecked((int)rowId));
    }
}
