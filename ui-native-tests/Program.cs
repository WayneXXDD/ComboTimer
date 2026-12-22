using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Component.GUI;
using WayneComboTimer;

internal static unsafe class Program
{
    private static readonly List<nint> allocations = [];
    private static int checks;
    private static T* New<T>(int count = 1) where T : unmanaged
    {
        var value = (T*)NativeMemory.AllocZeroed((nuint)(sizeof(T) * count));
        allocations.Add((nint)value);
        return value;
    }
    private static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new InvalidOperationException(message);
    }
    private static void Main()
    {
        try
        {
            Check((int)StringArrayType.ItemDetail==27 &&
                (int)NumberArrayType.ItemDetail==30, "Item detail SDK indices");
            var picker=New<AtkValue>(3);
            for(int i=-1;i<5;i++)
            {
                bool ok=PlanetSelection.Prepare(picker,i);
                Check(ok==(i>=0 && i<4),"Planet index bounds");
                if(ok) Check(picker[0].Int==11 && picker[1].UInt==(uint)i && picker[2].UInt==1,
                    "Planet picker callback layout");
            }
            var addon = New<AtkUnitBase>();
            addon->Id = 43;
            addon->RootNode = New<AtkResNode>();
            var list = (AtkResNode**)New<nint>(2);
            addon->UldManager.NodeList = list; addon->UldManager.NodeListCount = 2;
            var outer = New<AtkComponentNode>();
            outer->AtkResNode.Type = (NodeType)1007;
            outer->AtkResNode.NodeId = 71;
            outer->Component = New<AtkComponentBase>();
            list[0] = (AtkResNode*)outer;
            list[1] = addon->RootNode;
            var innerList = (AtkResNode**)New<nint>();
            outer->Component->UldManager.NodeList = innerList;
            outer->Component->UldManager.NodeListCount = 1;
            var leaf = New<AtkResNode>();
            leaf->NodeId = 4; leaf->Type = (NodeType)3;
            innerList[0] = leaf;

            var route = UiNodeRoute.Capture(addon, leaf);
            Check(route is not null && route.Resolve(addon) == leaf, "Live nested route must resolve.");
            Check(UiNodeRoute.Capture(addon, New<AtkResNode>()) is null, "Foreign pointers must not acquire a lease.");
            Check(route!.Resolve(null) == null, "Missing addons must never resolve a saved pointer.");
            addon->Id++;
            Check(route.Resolve(addon) == null, "A recycled addon ID must invalidate the route.");
            addon->Id--;
            var root = addon->RootNode;
            addon->RootNode = New<AtkResNode>();
            Check(route.Resolve(addon) == null, "A rebuilt root must invalidate the route.");
            addon->RootNode = root;
            addon->UldManager.NodeListCount = 0;
            Check(route.Resolve(addon) == null, "A shortened node list must reject the saved index.");
            addon->UldManager.NodeListCount = 2;
            var nextList = (AtkResNode**)New<nint>(2);
            nextList[0] = list[0]; nextList[1] = list[1];
            addon->UldManager.NodeList = nextList;
            Check(route.Resolve(addon) == null, "A replaced node list must invalidate even identical node addresses.");
            addon->UldManager.NodeList = list;
            var oldComponent = outer->Component;
            outer->Component = New<AtkComponentBase>();
            Check(route.Resolve(addon) == null, "A component rebuild must not follow old children.");
            outer->Component = oldComponent;
            innerList[0] = New<AtkResNode>();
            Check(route.Resolve(addon) == null, "A replaced leaf must not reuse the saved pointer.");
            innerList[0] = leaf;
            leaf->NodeId = 99;
            Check(route.Resolve(addon) == null, "A reused address with a changed node ID must not resolve.");
            leaf->NodeId = 4; leaf->Type = (NodeType)4;
            Check(route.Resolve(addon) == null, "A changed node type must invalidate the route.");
            leaf->Type = (NodeType)3;
            Check(route.Resolve(addon) == leaf, "Unchanged identity must remain resolvable after unrelated tests.");

            // A deliberately cyclic live tree must be bounded during discovery.
            outer->Component->UldManager.NodeList = list;
            outer->Component->UldManager.NodeListCount = 2;
            Check(UiNodeRoute.Capture(addon, leaf) is null, "Cyclic trees must terminate without leasing absent nodes.");
            Console.WriteLine($"PASS: {checks} native-layout route lifetime checks; no game or native setters invoked.");
        }
        finally { foreach (nint allocation in allocations) NativeMemory.Free((void*)allocation); }
    }
}
