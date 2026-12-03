using System.Threading;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class PartyFinderPageHook : IDisposable
{
    // Current DR public module and supplied FDR 1.1.3.0 agree on this function and +0x480 field.
    internal const string Signature = "48 89 5C 24 ?? 55 56 57 48 ?? ?? ?? ?? ?? ?? ?? 48 ?? ?? ?? ?? ?? ?? 48 ?? ?? ?? ?? ?? ?? 48 ?? ?? 48 89 85 ?? ?? ?? ?? 48 ?? ?? 0F";
    internal const int PageSizeOffset = 0x480;
    private delegate byte DisplayAmount(nint addon, int argument);
    private readonly Hook<DisplayAmount> hook;
    private readonly PageSizeOwnership ownership = new();
    private nint addonAddress, root;
    private ushort addonId;
    private int requested = 100, allowed, recognized, rejected;
    internal bool Recognized => Volatile.Read(ref recognized) != 0;
    internal bool Rejected => Volatile.Read(ref rejected) != 0;

    internal PartyFinderPageHook(IGameInteropProvider interop, ISigScanner scanner)
    {
        if (sizeof(AddonLookingForGroupBase) < PageSizeOffset + sizeof(short))
            throw new InvalidOperationException("The PF layout cannot contain the expected page-size field.");
        nint address = scanner.ScanText(Signature);
        if (address == 0) throw new InvalidOperationException("PF display function was not resolved.");
        hook = interop.HookFromAddress<DisplayAmount>(address, Detour);
        try { hook.Enable(); }
        catch { hook.Dispose(); throw; }
    }
    internal void Suspend() => Volatile.Write(ref allowed, 0);

    internal void Publish(AtkUnitBase* addon, int size, bool active)
    {
        Suspend();
        if (addon == null || !addon->IsReady || addon->RootNode == null)
        { Forget(); return; }
        if ((nint)addon != addonAddress || addon->Id != addonId || (nint)addon->RootNode != root)
        {
            ownership.Clear(); Volatile.Write(ref recognized, 0); Volatile.Write(ref rejected, 0);
            addonAddress = (nint)addon; addonId = addon->Id; root = (nint)addon->RootNode;
        }
        Volatile.Write(ref requested, Math.Clamp(size, 1, 100));
        Volatile.Write(ref allowed, active ? 1 : 0);
    }

    private byte Detour(nint address, int argument)
    {
        // No service calls, allocation, string creation, or saved-pointer dereference in the callback.
        // The pointer supplied by the game must match a currently published live PF addon generation.
        if (Volatile.Read(ref allowed) != 0 && address != 0 && address == addonAddress)
        {
            var addon = (AtkUnitBase*)address;
            if (addon->Id == addonId && (nint)addon->RootNode == root)
            {
                var field = (short*)(address + PageSizeOffset);
                if (ownership.TryApply(*field, Volatile.Read(ref requested), out short value))
                { *field = value; Volatile.Write(ref recognized, 1); Volatile.Write(ref rejected, 0); }
                else Volatile.Write(ref rejected, 1);
            }
        }
        // Never touch addon memory after Original: it may close or rebuild the window.
        return hook.Original(address, argument);
    }

    internal void Restore(AtkUnitBase* current)
    {
        Suspend();
        if (current != null && (nint)current == addonAddress && current->Id == addonId &&
            (nint)current->RootNode == root)
        {
            var field = (short*)((nint)current + PageSizeOffset);
            *field = ownership.Restore(*field);
        }
        Forget();
    }
    internal void Forget()
    {
        Suspend(); addonAddress = root = 0; addonId = 0; ownership.Clear();
        Volatile.Write(ref recognized, 0); Volatile.Write(ref rejected, 0);
    }
    public void Dispose()
    {
        Suspend();
        Exception? first = null;
        try { hook.Disable(); } catch (Exception error) { first = error; }
        try { hook.Dispose(); }
        catch (Exception error) { throw first is null ? error : new AggregateException(first, error); }
        if (first != null) throw first;
    }
}
