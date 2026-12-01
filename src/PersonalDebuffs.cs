using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class PersonalDebuffs
{
    private sealed record SavedLayout(nint Root, List<NodeState> Nodes);
    private readonly Dictionary<nint, SavedLayout> originals = [];
    private readonly record struct NodeState(nint Address, uint Id, float X, float Y, float ScaleX, float ScaleY);
    internal string? Status { get; private set; }

    internal void Update(AtkUnitBase* addon, string name, bool enabled, IBattleChara? target, uint playerId, float scale)
    {
        if (addon == null) return;
        if (!enabled || target == null || playerId == 0)
        {
            Restore(addon); Status = null; return;
        }
        if (!float.IsFinite(scale))
        {
            Restore(addon); Status = "縮放設定無效，已暫停本次放大。"; return;
        }
        int first = name == "_TargetInfoBuffDebuff" ? 31 : 32;
        int second = name == "_TargetInfoBuffDebuff" ? 16 : 17;
        if (!Valid(addon, first, second))
        {
            Restore(addon);
            Status = "目標狀態欄結構不符，已暫停本次放大；其他功能繼續運作。";
            return;
        }
        Status = null;
        var key = (nint)addon;
        if (originals.TryGetValue(key, out var previous) && !SameLayout(addon, previous, first, second))
        {
            // A new root/list belongs to a new HUD generation. Do not dereference the old nodes.
            if (previous.Root == (nint)addon->RootNode)
                Restore(addon);
            else originals.Remove(key);
        }
        if (!originals.ContainsKey(key))
        {
            var saved = new List<NodeState>(30);
            for (int i = first; i >= second - 14; i--)
            {
                var node = addon->UldManager.NodeList[i];
                saved.Add(new((nint)node, node->NodeId, node->X, node->Y, node->ScaleX, node->ScaleY));
            }
            originals[key] = new((nint)addon->RootNode, saved);
        }

        // Preserve BigPlayerDebuffs' count-and-leading-icons rule.
        int own = 0;
        foreach (var status in target.StatusList)
            if (status.SourceId == playerId && status.StatusId != 0 && ++own == 15) break;
        scale = Math.Clamp(scale, .5f, 4);
        for (int i = 0; i < 15; i++)
        {
            var node = addon->UldManager.NodeList[first - i];
            var desired = PersonalDebuffLayout.FirstRow(i, own, scale);
            if (node->ScaleX != desired.Scale || node->ScaleY != desired.Scale)
                node->SetScale(desired.Scale, desired.Scale);
            if (node->X != desired.X || node->Y != desired.Y)
                node->SetPositionFloat(desired.X, desired.Y);
        }
        var rowY = PersonalDebuffLayout.SecondRow(own, scale);
        for (int i = second; i >= second - 14; i--)
        {
            var node = addon->UldManager.NodeList[i];
            if (node->Y != rowY) node->SetPositionFloat(node->X, rowY);
        }
    }

    private static bool Valid(AtkUnitBase* addon, int first, int second)
    {
        if (addon->RootNode == null || addon->UldManager.NodeList == null ||
            addon->UldManager.NodeListCount <= first || addon->UldManager.NodeListCount > 4096) return false;
        for (int i = first; i >= second - 14; i--)
        {
            var node = addon->UldManager.NodeList[i];
            if (node == null || (int)node->Type < 1000) return false;
        }
        return true;
    }

    private static bool SameLayout(AtkUnitBase* addon, SavedLayout saved, int first, int second)
    {
        // The list array may move when another display adds a node; that is not a new HUD generation.
        if (saved.Root != (nint)addon->RootNode) return false;
        int index = 0;
        for (int i = first; i >= second - 14; i--, index++)
        {
            var node = addon->UldManager.NodeList[i];
            if (index >= saved.Nodes.Count || (nint)node != saved.Nodes[index].Address ||
                node->NodeId != saved.Nodes[index].Id) return false;
        }
        return true;
    }

    internal void Restore(AtkUnitBase* addon)
    {
        if (addon == null || !originals.Remove((nint)addon, out var saved) ||
            addon->RootNode == null || addon->UldManager.NodeList == null ||
            saved.Root != (nint)addon->RootNode || addon->UldManager.NodeListCount > 4096) return;
        foreach (var item in saved.Nodes)
        {
            for (int i = 0; i < addon->UldManager.NodeListCount; i++)
            {
                var node = addon->UldManager.NodeList[i];
                if (node == null || (nint)node != item.Address || node->NodeId != item.Id) continue;
                if (node->X != item.X || node->Y != item.Y) node->SetPositionFloat(item.X, item.Y);
                if (node->ScaleX != item.ScaleX || node->ScaleY != item.ScaleY) node->SetScale(item.ScaleX, item.ScaleY);
                break;
            }
        }
    }
}
