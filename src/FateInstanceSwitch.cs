using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel;
using GameAddon = Lumina.Excel.Sheets.Addon;

namespace WayneComboTimer;

internal sealed unsafe class FateInstanceSwitch(
    FateGame game, IDataManager data, IClientState client, IObjectTable objects, ITargetManager targets,
    ICondition conditions, IGameGui gui)
{
    private enum Step { Idle, ApproachCrystal, CrystalMenu, InstanceMenu, Transition }
    private Step step;
    private uint territory;
    private int original;
    private int requested;
    private int destination;
    private ulong crystalId;
    private long deadline;
    private long nextAction;
    private long lastAutomaticAttempt;
    private bool teleported;
    private bool mountAfter;
    private bool automatic;
    private string? travelEntry;
    internal bool Active => step != Step.Idle;
    internal string Status { get; private set; } = "待命";
    internal int Revision { get; private set; }
    internal static int Current => UIState.Instance() is var p && p != null ? (int)p->PublicInstance.InstanceId : 0;

    internal bool Start(int number, bool duringFate, long now)
    {
        if (Active || duringFate && now - lastAutomaticAttempt < 90000 && lastAutomaticAttempt != 0) return false;
        if (duringFate && Current != 0) lastAutomaticAttempt = now;
        if (!client.IsLoggedIn || Current == 0 || !game.Outdoor(client.TerritoryType) ||
            conditions[ConditionFlag.InCombat] || conditions[ConditionFlag.InFlight] || Blocked() ||
            number < 0 || number > 9 || number == Current || VisibleMenu())
        {
            if (!duringFate) Status = "請在具有分流的野外地圖、脫戰且關閉對話選單後再試";
            return false;
        }
        territory = client.TerritoryType;
        original = Current;
        requested = number;
        destination = 0;
        automatic = duringFate;
        teleported = false;
        mountAfter = conditions[ConditionFlag.Mounted];
        step = Step.ApproachCrystal;
        nextAction = now;
        deadline = now + 45000;
        Status = "前往同地圖的以太之光";
        return true;
    }

    internal void Update(long now)
    {
        if (!Active) return;
        if (!client.IsLoggedIn || client.TerritoryType != territory || now >= deadline || conditions[ConditionFlag.InCombat])
        {
            Stop("切換分流未完成");
            return;
        }
        if (conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51] || now < nextAction) return;
        switch (step)
        {
            case Step.ApproachCrystal:
                if (Blocked() || VisibleMenu()) return;
                if (objects.LocalPlayer is not { } player) return;
                IGameObject? crystal = NearestCrystal(player.Position);
                if (crystal == null)
                {
                    if (teleported) return;
                    teleported = game.Teleport(territory);
                    if (!teleported) Stop("目前無法傳送到以太之光");
                    else nextAction = now + 4500;
                    return;
                }
                if (conditions[ConditionFlag.Mounted])
                {
                    game.SetMount(false);
                    nextAction = now + 1000;
                    return;
                }
                targets.Target = crystal;
                crystalId = crystal.GameObjectId;
                if (FateGame.Interact(crystal)) { step = Step.CrystalMenu; Status = "等待以太之光選單"; }
                break;

            case Step.CrystalMenu:
            case Step.InstanceMenu:
                if (targets.Target?.GameObjectId != crystalId) { Stop("已取消以太之光目標"); return; }
                SelectMenu(now);
                break;

            case Step.Transition:
                if (Current != destination || Current == original || Blocked()) return;
                Revision++;
                if (mountAfter && !conditions[ConditionFlag.Mounted]) game.SetMount(true);
                Stop("已切換到分流 " + destination);
                break;
        }
    }

    private void SelectMenu(long now)
    {
        var addon = gui.GetAddonByName<AddonSelectString>("SelectString");
        if (addon == null || !addon->IsReady || !addon->IsVisible) return;
        int count = addon->PopupMenu.PopupMenu.EntryCount;
        if (count is < 1 or > 20) return;
        var map = new Dictionary<int, int>();
        string travel = travelEntry ??= ReadTravelEntry();
        int travelIndex = -1;
        for (int i = 0; i < count; i++)
        {
            nint address = (nint)addon->PopupMenu.PopupMenu.EntryNames[i].Value;
            if (address == 0) continue;
            string label = MemoryHelper.ReadSeStringNullTerminated(address).TextValue;
            if (travel.Length != 0 && label.Contains(travel, StringComparison.OrdinalIgnoreCase)) travelIndex = i;
            for (int number = 1; number <= 9; number++)
                if (label.Contains((char)(0xE0B0 + number))) map.TryAdd(number, i);
        }
        if (map.Count != 0 && (step == Step.InstanceMenu || IsCongestionMenu(addon)))
        {
            destination = FateSupportRules.ChooseInstance(original, requested, map.Keys);
            if (destination == 0) { Stop("選單內找不到可切換的分流"); return; }
            Select(addon, map[destination]);
            step = Step.Transition;
            Status = "等待切換到分流 " + destination;
            nextAction = now + 650;
        }
        else if (step == Step.CrystalMenu && travelIndex >= 0)
        {
            Select(addon, travelIndex);
            step = Step.InstanceMenu;
            nextAction = now + 650;
        }
    }

    private static void Select(AddonSelectString* addon, int index)
    {
        AtkValue value = default;
        value.SetInt(index);
        addon->FireCallback(1, &value, true);
    }

    private string ReadTravelEntry()
    {
        try { return data.GetExcelSheet<RawRow>(client.ClientLanguage, "transport/Aetheryte").GetRow(16).ReadStringColumn(1).ToString().Trim(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KeyNotFoundException or NotSupportedException)
        {
            return client.ClientLanguage switch
            {
                Dalamud.Game.ClientLanguage.Japanese => "インスタンスエリアへ移動",
                Dalamud.Game.ClientLanguage.German or Dalamud.Game.ClientLanguage.French => "",
                _ => "Travel to Instanced Area",
            };
        }
    }

    private bool IsCongestionMenu(AddonSelectString* addon)
    {
        var ui = UIState.Instance();
        if (ui != null && ui->PublicInstance.AddonId == addon->Id) return true;
        var title = addon->GetTextNodeById(2);
        return title != null && title->NodeText.ToString() == data.GetExcelSheet<GameAddon>().GetRow(2090).Text.ToString();
    }

    private IGameObject? NearestCrystal(Vector3 from)
    {
        IGameObject? nearest = null;
        float max = 10 * 10;
        foreach (var obj in objects)
        {
            if (obj.ObjectKind != ObjectKind.Aetheryte || !obj.IsTargetable) continue;
            float distance = Vector3.DistanceSquared(from, obj.Position);
            if (distance >= max) continue;
            max = distance;
            nearest = obj;
        }
        return nearest;
    }

    private bool Blocked() => conditions[ConditionFlag.Casting] || conditions[ConditionFlag.OccupiedInEvent] ||
        conditions[ConditionFlag.OccupiedInQuestEvent] || conditions[ConditionFlag.WatchingCutscene];
    private bool VisibleMenu()
    {
        var menu = gui.GetAddonByName<AddonSelectString>("SelectString");
        return menu != null && menu->IsVisible;
    }

    internal void CancelAutomatic() { if (automatic && Active) Stop("已停止自動切線"); }
    internal void Stop(string status)
    {
        step = Step.Idle;
        if (crystalId != 0 && targets.Target?.GameObjectId == crystalId) targets.Target = null;
        crystalId = 0;
        Status = status;
    }
}
