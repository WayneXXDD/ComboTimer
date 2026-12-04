using System.Numerics;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;

namespace WayneComboTimer;

internal interface ISecretNative : IDisposable
{
    bool Active { get; set; }
    void Tick(long now);
}
internal abstract class SecretNativeBase(Action<Exception> failure) : ISecretNative
{
    protected readonly RoutineHookLifetime Lifetime = new();
    private volatile bool active;
    public virtual bool Active { get => active; set => active = value; }
    protected void Fault(Exception error) { Active = false; failure(error); }
    protected void Initialize(Action initialize)
    {
        try { initialize(); Lifetime.Enable(); }
        catch { Lifetime.Dispose(); throw; }
    }
    public virtual void Tick(long now) { }
    public virtual void Dispose() { Active = false; Lifetime.Dispose(); }
}
internal sealed class WalkableCastingNative : SecretNativeBase
{
    private delegate bool SlowCasting(uint actionId);
    private Hook<SlowCasting> hook = null!;
    internal WalkableCastingNative(RoutineNativeSupport memory, IGameInteropProvider interop, Action<Exception> failure) : base(failure)
        => Initialize(() => hook = RoutineNativeSupport.Hook<SlowCasting>(Lifetime, interop,
            memory.Function(SecretSignatures.WalkableCasting), Detour));
    private bool Detour(uint actionId) => Active ? false : hook.Original(actionId);
}
internal sealed unsafe class NoClipNative : SecretNativeBase
{
    private delegate nint Collision(nint control, Vector3* expectedPosition, nint state,
        Vector3* currentPosition, nint flags, ushort movementType);
    private Hook<Collision> hook = null!;
    internal NoClipNative(RoutineNativeSupport memory, IGameInteropProvider interop, Action<Exception> failure) : base(failure)
        => Initialize(() => hook = RoutineNativeSupport.Hook<Collision>(Lifetime, interop,
            memory.Function(SecretSignatures.NoClip), Detour));
    private nint Detour(nint control, Vector3* expectedPosition, nint state, Vector3* currentPosition, nint flags, ushort movementType)
        => Active ? 0 : hook.Original(control, expectedPosition, state, currentPosition, flags, movementType);
}
internal static class SecretSignatures
{
    // Recovered statically from the supplied FDR export; resolve and validate before enabling each module.
    internal const string WalkableCasting = "81 F9 ?? ?? ?? ?? 74 ?? 81 F9 ?? ?? ?? ?? 74 ?? 32 C0 C3 B0 ?? C3 CC CC CC CC CC CC CC CC CC CC 40 53";
    internal const string NoClip = "48 89 74 24 ?? 48 89 7C 24 ?? 55 41 56 41 57 48 8D AC 24 ?? ?? ?? ?? 48 81 EC ?? ?? ?? ?? F3 0F 10 42";
    internal const string Return = "E8 ?? ?? ?? ?? 66 0F 1F 84 00 ?? ?? ?? ?? 48 83 EF 10";
    internal const string ReturnBranch = "75 ?? 48 8B CE E8 ?? ?? ?? ?? 66 0F 1F 84 00";
    internal const string ActionOpcode = "C7 44 24 ?? ?? ?? ?? ?? 45 33 C0 48 C7 44 24 ?? ?? ?? ?? ?? 89 7C 24";
}
