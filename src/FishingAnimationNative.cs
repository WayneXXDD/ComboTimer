using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Resource;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using InteropGenerator.Runtime;

namespace WayneComboTimer;

internal sealed unsafe class FishingAnimationNative : SecretNativeBase
{
    private Hook<ResourceManager.Delegates.GetResourceSync> sync = null!;
    private Hook<ResourceManager.Delegates.GetResourceAsync> async = null!;
    private static readonly uint EmptyPathHash = SecretRules.PathHash("vfx/path/nothing.avfx"u8);
    internal FishingAnimationNative(RoutineNativeSupport memory, IGameInteropProvider interop, Action<Exception> failure) : base(failure)
    {
        Initialize(() =>
        {
            nint syncAddress = (nint)ResourceManager.MemberFunctionPointers.GetResourceSync;
            nint asyncAddress = (nint)ResourceManager.MemberFunctionPointers.GetResourceAsync;
            if (!memory.IsCode(syncAddress) || !memory.IsCode(asyncAddress))
                throw new InvalidOperationException("Resource-loader bindings are unavailable in this game version.");
            sync = RoutineNativeSupport.Hook<ResourceManager.Delegates.GetResourceSync>(Lifetime, interop, syncAddress, Sync);
            async = RoutineNativeSupport.Hook<ResourceManager.Delegates.GetResourceAsync>(Lifetime, interop, asyncAddress, Async);
        });
    }
    private bool Block(CStringPointer path)
        => Active && path.HasValue && FishingAnimationPaths.All.Contains(path.ToString());
    private ResourceHandle* Sync(ResourceManager* manager, ResourceCategory* category, uint* type, uint* hash,
        CStringPointer path, void* unknown, void* debug, uint debugInt)
    {
        bool block;
        try { block = Block(path); }
        catch (Exception error) { Fault(error); block = false; }
        if (!block || hash == null) return sync.Original(manager, category, type, hash, path, unknown, debug, debugInt);
        // The replacement string and hash stay alive through the original call. Never mutate the caller's hash.
        uint replacementHash = EmptyPathHash;
        fixed (byte* empty = "vfx/path/nothing.avfx\0"u8)
            return sync.Original(manager, category, type, &replacementHash, empty, unknown, debug, debugInt);
    }
    private ResourceHandle* Async(ResourceManager* manager, ResourceCategory* category, uint* type, uint* hash,
        CStringPointer path, void* unknown, bool isUnknown, void* debug, uint debugInt)
    {
        bool block;
        try { block = Block(path); }
        catch (Exception error) { Fault(error); block = false; }
        if (!block || hash == null) return async.Original(manager, category, type, hash, path, unknown, isUnknown, debug, debugInt);
        uint replacementHash = EmptyPathHash;
        fixed (byte* empty = "vfx/path/nothing.avfx\0"u8)
            return async.Original(manager, category, type, &replacementHash, empty, unknown, isUnknown, debug, debugInt);
    }
}
