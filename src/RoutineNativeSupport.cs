using System.Runtime.InteropServices;
using Dalamud;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;

namespace WayneComboTimer;

internal sealed class RoutineNativeSupport
{
    private readonly ISigScanner scanner;
    private readonly long moduleStart, moduleEnd, textStart, textEnd;
    internal RoutineNativeSupport(ISigScanner scanner)
    {
        this.scanner = scanner;
        moduleStart = scanner.Module.BaseAddress.ToInt64(); moduleEnd = moduleStart + scanner.Module.ModuleMemorySize;
        textStart = moduleStart + scanner.TextSectionOffset; textEnd = textStart + scanner.TextSectionSize;
    }
    internal nint Function(string signature)
    {
        nint value = scanner.ScanText(signature); // Dalamud resolves leading E8/E9 calls itself.
        if (!IsCode(value.ToInt64())) throw new InvalidOperationException("Native target is outside the current game text section.");
        return value;
    }
    internal bool IsCode(long value) => value >= textStart && value < textEnd;
    internal byte[] Read(nint address, int count)
    {
        long value = address.ToInt64();
        if (count < 0 || value < moduleStart || value > moduleEnd - count ||
            !SafeMemory.ReadBytes(address, count, out var bytes))
            throw new InvalidOperationException("Could not read the expected game module range.");
        return bytes;
    }
    internal nint Lua(nint setup, string name)
    {
        int length = (int)Math.Min(8192, textEnd - setup.ToInt64());
        var code = Read(setup,length);
        string? ReadName(long address)
        {
            if (address < moduleStart || address >= moduleEnd) return null;
            int count = (int)Math.Min(128,moduleEnd-address);
            if (!SafeMemory.ReadBytes((nint)address,count,out var bytes)) return null;
            int end = Array.IndexOf(bytes,(byte)0);
            return end < 0 ? null : System.Text.Encoding.ASCII.GetString(bytes,0,end);
        }
        return (nint)LuaRegistration.Resolve(code, setup.ToInt64(), name, ReadName, IsCode);
    }
    internal static Hook<T> Hook<T>(RoutineHookLifetime lifetime, IGameInteropProvider interop, nint address, T detour) where T : Delegate
    {
        var hook = interop.HookFromAddress<T>(address,detour);
        lifetime.Add(new Handle<T>(hook)); return hook;
    }
    private sealed class Handle<T>(Hook<T> hook) : IRoutineHook where T : Delegate
    {
        public void Enable() => hook.Enable();
        public void Disable() => hook.Disable();
        public void Dispose() => hook.Dispose();
    }
}

internal sealed class CutsceneBranchPatch : IRoutineHook
{
    private readonly nint address;
    private readonly byte displacement;
    private bool owned;
    internal CutsceneBranchPatch(RoutineNativeSupport memory)
    {
        address = memory.Function(RoutineSignatures.SceneUnskippable);
        var original = memory.Read(address,2);
        if (original[0] != 0x75) throw new InvalidOperationException("The cutscene branch is already modified or has changed.");
        displacement = original[1];
    }
    public void Enable()
    {
        if (owned) return;
        if (!SafeMemory.ReadBytes(address,2,out var bytes) || bytes[0] != 0x75 || bytes[1] != displacement)
            throw new InvalidOperationException("The cutscene branch no longer matches the reviewed version.");
        if (!SafeMemory.WriteBytes(address,[0xeb])) throw new InvalidOperationException("Could not enable the cutscene branch patch.");
        owned = true;
    }
    public void Disable()
    {
        if (!owned) return;
        if (!SafeMemory.ReadBytes(address,2,out var bytes)) throw new InvalidOperationException("Could not inspect the owned cutscene patch.");
        if (bytes[0] == 0xeb && bytes[1] == displacement && !SafeMemory.WriteBytes(address,[0x75]))
            throw new InvalidOperationException("Could not restore the cutscene branch.");
        owned = false;
    }
    internal void Forget() => owned = false;
    public void Dispose() => Disable();
}
