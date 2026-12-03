using Dalamud.Hooking;
using Dalamud.Plugin.Services;

namespace WayneComboTimer.MovementPreparation;

// Compile-only preparation. Nothing in the shipping plugin constructs this adapter.
internal sealed class MovementSpeedNativeAdapter : IMovementSpeedHook
{
    internal const string Signature =
        "40 57 48 83 EC ?? 48 8B F9 48 8B 49 ?? 48 8B 01 FF 90 ?? ?? ?? ?? 48 85 C0 75";

    private delegate float CalculateSpeed(nint argument);
    private readonly Hook<CalculateSpeed> hook;
    private readonly Func<float, float> transform;

    internal MovementSpeedNativeAdapter(
        IGameInteropProvider interop, ISigScanner scanner, Func<float, float> transform)
    {
        ArgumentNullException.ThrowIfNull(interop);
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(transform);
        this.transform = transform;
        // Scan before allocating a hook; a missing signature leaves no installed resources.
        nint address = scanner.ScanText(Signature);
        hook = interop.HookFromAddress<CalculateSpeed>(address, Detour);
    }

    private float Detour(nint argument)
    {
        float original = hook.Original(argument);
        return transform(original);
    }

    public void Enable() => hook.Enable();
    public void Disable() => hook.Disable();
    public void Dispose() => hook.Dispose();
}
