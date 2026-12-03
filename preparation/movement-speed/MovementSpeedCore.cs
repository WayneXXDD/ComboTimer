using System.Threading;

namespace WayneComboTimer.MovementPreparation;

// Preparation only. The shipping plugin does not reference this directory.
public sealed class MovementSpeedSettings
{
    public bool Enabled { get; set; }
    public float Multiplier { get; set; } = 1f;

    public void Normalize() => Multiplier = MovementSpeedRules.Normalize(Multiplier);
}

internal static class MovementSpeedRules
{
    internal const float MinimumMultiplier = .01f;
    internal const float MaximumMultiplier = 10f;

    internal static float Normalize(float value)
        => float.IsFinite(value) && value > 0
            ? Math.Clamp(value, MinimumMultiplier, MaximumMultiplier)
            : 1f;

    // The native adapter calls Original exactly once, then passes its return value here.
    internal static float Apply(float original, float multiplier)
    {
        if (!float.IsFinite(original) || original <= 0) return original;
        float result = original * Normalize(multiplier);
        return float.IsFinite(result) ? result : original;
    }
}

internal interface IMovementSpeedHook : IDisposable
{
    // Creation must return a disabled hook and clean up any failed partial construction.
    void Enable();
    void Disable();
}

internal enum MovementSpeedState
{
    Disabled, Identity, WaitingForPlayer, Conflict, Active, Faulted, Disposed
}

// All lifecycle calls belong on the Dalamud framework thread.
// Transform only reads published scalar values; it performs no logging or allocation.
internal sealed class MovementSpeedCore(
    Func<Func<float, float>, IMovementSpeedHook> create) : IDisposable
{
    private IMovementSpeedHook? hook;
    private float multiplier = 1f;
    private bool applying;
    private bool faulted;
    private bool disposed;

    internal MovementSpeedState State { get; private set; }
    internal Exception? LastError { get; private set; }

    internal float Transform(float original)
        => Volatile.Read(ref applying)
            ? MovementSpeedRules.Apply(original, Volatile.Read(ref multiplier))
            : original;

    internal void Update(bool enabled, float value, bool playerReady, bool conflict)
    {
        if (disposed) return;
        Volatile.Write(ref multiplier, MovementSpeedRules.Normalize(value));

        if (!enabled)
        {
            if (Deactivate(MovementSpeedState.Disabled))
            {
                faulted = false;
                LastError = null;
            }
            return;
        }
        if (faulted) { State = MovementSpeedState.Faulted; return; }
        if (conflict) { Deactivate(MovementSpeedState.Conflict); return; }
        if (!playerReady) { Deactivate(MovementSpeedState.WaitingForPlayer); return; }
        if (Volatile.Read(ref multiplier) == 1f)
        {
            Deactivate(MovementSpeedState.Identity);
            return;
        }

        try
        {
            if (hook is null)
            {
                hook = create(Transform)
                    ?? throw new InvalidOperationException("Hook factory returned null.");
                Volatile.Write(ref applying, true);
                hook.Enable();
            }
            else Volatile.Write(ref applying, true);
            State = MovementSpeedState.Active;
        }
        catch (Exception error)
        {
            Volatile.Write(ref applying, false);
            var cleanupError = Release();
            LastError = cleanupError is null ? error : new AggregateException(error, cleanupError);
            faulted = true;
            State = MovementSpeedState.Faulted;
        }
    }

    private bool Deactivate(MovementSpeedState state)
    {
        // Return to native math before attempting physical hook removal.
        Volatile.Write(ref applying, false);
        var error = Release();
        if (error is not null)
        {
            LastError = error;
            faulted = true;
            State = MovementSpeedState.Faulted;
            return false;
        }
        State = state;
        return true;
    }

    private Exception? Release()
    {
        if (hook is null) return null;
        Exception? disableError = null;
        Exception? disposeError = null;
        try { hook.Disable(); }
        catch (Exception error) { disableError = error; }
        try { hook.Dispose(); hook = null; }
        catch (Exception error) { disposeError = error; }
        // Keep a failed-disposal hook reachable so a later cleanup can retry.
        return disableError is not null && disposeError is not null
            ? new AggregateException(disableError, disposeError)
            : disableError ?? disposeError;
    }

    public void Dispose()
    {
        disposed = true;
        Volatile.Write(ref applying, false);
        var error = Release();
        if (error is not null) LastError = error;
        State = MovementSpeedState.Disposed;
    }
}
