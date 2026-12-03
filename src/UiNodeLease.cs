using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

// A route is replayed through the current live addon. Saved node pointers are identity tokens only.
internal sealed unsafe class UiNodeRoute
{
    private readonly Step[] steps;
    private readonly nint root, addonAddress;
    private readonly ushort addonId;
    private readonly uint nodeId;
    private readonly ushort nodeType;
    internal nint Address { get; }
    private readonly record struct Step(nint List, int Index, nint Node, nint Component);

    private UiNodeRoute(AtkUnitBase* addon, AtkResNode* node, Step[] steps)
    {
        addonAddress = (nint)addon; addonId = addon->Id; root = (nint)addon->RootNode;
        Address = (nint)node; nodeId = node->NodeId; nodeType = (ushort)node->Type;
        this.steps = steps;
    }

    internal static UiNodeRoute? Capture(AtkUnitBase* addon, AtkResNode* target)
    {
        if (addon == null || addon->RootNode == null || target == null) return null;
        var path = new List<Step>();
        int budget = 4096;
        return Find(&addon->UldManager, target, path, 0, ref budget)
            ? new(addon, target, path.ToArray()) : null;
    }

    private static bool Find(AtkUldManager* manager, AtkResNode* target, List<Step> path, int depth, ref int budget)
    {
        if (manager == null || manager->NodeList == null || manager->NodeListCount > 4096 || depth > 16) return false;
        for (int i = 0; i < manager->NodeListCount && budget-- > 0; i++)
        {
            var node = manager->NodeList[i];
            if (node == null) continue;
            var component = (ushort)node->Type >= 1000 ? ((AtkComponentNode*)node)->Component : null;
            path.Add(new((nint)manager->NodeList, i, (nint)node, (nint)component));
            if (node == target) return true;
            if (component != null && Find(&component->UldManager, target, path, depth + 1, ref budget)) return true;
            path.RemoveAt(path.Count - 1);
        }
        return false;
    }

    internal AtkResNode* Resolve(AtkUnitBase* addon)
    {
        if (addon == null || (nint)addon != addonAddress || addon->Id != addonId ||
            (nint)addon->RootNode != root) return null;
        var manager = &addon->UldManager;
        AtkResNode* node = null;
        for (int i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            if (manager->NodeList == null || (nint)manager->NodeList != step.List ||
                step.Index < 0 || step.Index >= manager->NodeListCount) return null;
            node = manager->NodeList[step.Index];
            if (node == null || (nint)node != step.Node) return null;
            if (i + 1 == steps.Length) break;
            if ((ushort)node->Type < 1000) return null;
            var component = ((AtkComponentNode*)node)->Component;
            if (component == null || (nint)component != step.Component) return null;
            manager = &component->UldManager;
        }
        return node != null && node->NodeId == nodeId && (ushort)node->Type == nodeType ? node : null;
    }
}

internal sealed unsafe class UiNodeLease(UiNodeRoute route, UiGeometry original)
{
    private readonly UiGeometryLease geometry = new(original);
    internal nint Address => route.Address;
    internal bool IsLive(AtkUnitBase* addon) => route.Resolve(addon) != null;
    internal static UiGeometry Read(AtkResNode* node)
        => new(node->Width, node->Height, node->X, node->Y, node->ScaleX, node->ScaleY);

    private static void Write(AtkResNode* node, UiGeometry before, UiGeometry after)
    {
        if (before.Width != after.Width) node->SetWidth(after.Width);
        if (before.Height != after.Height) node->SetHeight(after.Height);
        if (before.X != after.X) node->SetXFloat(after.X);
        if (before.Y != after.Y) node->SetYFloat(after.Y);
        if (before.ScaleX != after.ScaleX || before.ScaleY != after.ScaleY) node->SetScale(after.ScaleX, after.ScaleY);
    }

    internal bool Apply(AtkUnitBase* addon, UiPatch patch)
    {
        var node = route.Resolve(addon);
        if (node == null) return false;
        var current = Read(node);
        Write(node, current, geometry.Apply(current, patch));
        return true;
    }

    internal void Restore(AtkUnitBase* addon)
    {
        var node = route.Resolve(addon);
        if (node == null) return;
        var current = Read(node);
        Write(node, current, geometry.Restore(current));
    }
}
