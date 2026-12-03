using System.Threading;

namespace WayneComboTimer;

internal interface IAutoRefocusHook : IDisposable
{
    void Enable();
    void Disable();
}

// All lifecycle, snapshot and restore calls run on the framework thread.
// The native callback publishes only one scalar intent through the mailbox.
internal sealed class AutoRefocusRuntime(
    Func<Action<ulong>, IAutoRefocusHook> create,
    Func<RefocusObject?> current,
    Func<ulong, RefocusObject?> find,
    Action<ulong> restore) : IDisposable
{
    private const long NoIntent = -1;
    private readonly AutoRefocusMemory memory = new();
    private IAutoRefocusHook? hook;
    private long pendingIntent = NoIntent;
    private long restoringId;
    private long nextPoll, retryCleanup;
    private int resetRequested;
    private bool capturing, faulted, disposed;
    internal AutoRefocusState State { get; private set; }
    internal Exception? LastError { get; private set; }
    internal ulong RememberedId => memory.DesiredId;

    private void Capture(ulong id)
    {
        if (Volatile.Read(ref capturing) &&
            (!AutoRefocusMemory.Valid(id) || Volatile.Read(ref restoringId) != unchecked((long)id)))
            Interlocked.Exchange(ref pendingIntent, AutoRefocusMemory.Valid(id) ? unchecked((long)id) : 0);
    }

    internal void Suspend()
    {
        Volatile.Write(ref capturing, false);
        Interlocked.Exchange(ref resetRequested, 1);
    }

    internal void Retry()
    {
        Volatile.Write(ref capturing, false);
        var error = Release();
        memory.Clear();
        Interlocked.Exchange(ref pendingIntent, NoIntent);
        nextPoll = retryCleanup = 0;
        faulted = error is not null;
        LastError = error;
    }

    internal void Update(bool enabled, bool ready, bool duty, bool conflict, long now)
    {
        if (disposed) return;
        if (Interlocked.Exchange(ref resetRequested, 0) != 0)
        { memory.Clear(); Interlocked.Exchange(ref pendingIntent, NoIntent); nextPoll = 0; }

        if (!enabled || !ready || !duty || conflict)
        {
            Stop(!enabled ? AutoRefocusState.Disabled : conflict ? AutoRefocusState.Conflict
                : AutoRefocusState.WaitingForDuty, now);
            return;
        }
        if (faulted) { State = AutoRefocusState.Faulted; return; }

        try
        {
            bool force = false;
            if (hook is null)
            {
                hook = create(Capture) ?? throw new InvalidOperationException("Focus hook factory returned null.");
                Volatile.Write(ref capturing, true);
                hook.Enable();
                force = true;
            }
            else Volatile.Write(ref capturing, true);
            State = AutoRefocusState.Active;
            long intent = Interlocked.Exchange(ref pendingIntent, NoIntent);
            if (intent != NoIntent) { memory.Intent(unchecked((ulong)intent)); force = true; }
            if (!force && now < nextPoll) return;
            nextPoll = now + 250;

            var focused = current();
            memory.Observe(focused);
            // Any current focus belongs to the user, even if it differs from the remembered target.
            if (focused is not null || !AutoRefocusMemory.Valid(memory.DesiredId)) return;
            var candidate = find(memory.DesiredId);
            if (candidate is { } value && memory.Matches(value))
            {
                Interlocked.Exchange(ref restoringId, unchecked((long)value.Id));
                try { restore(value.Id); }
                finally { Interlocked.Exchange(ref restoringId, 0); }
            }
        }
        catch (Exception error)
        {
            Volatile.Write(ref capturing, false);
            var cleanup = Release();
            LastError = cleanup is null ? error : new AggregateException(error, cleanup);
            faulted = true;
            retryCleanup = now + 1000;
            memory.Clear();
            State = AutoRefocusState.Faulted;
        }
    }

    private void Stop(AutoRefocusState state, long now)
    {
        Volatile.Write(ref capturing, false);
        Interlocked.Exchange(ref pendingIntent, NoIntent);
        memory.Clear();
        nextPoll = 0;
        if (hook is not null && now < retryCleanup)
        { State = AutoRefocusState.Faulted; return; }
        var error = Release();
        if (error is not null)
        {
            LastError = error;
            faulted = true;
            retryCleanup = now + 1000;
        }
        State = faulted ? AutoRefocusState.Faulted : state;
    }

    private Exception? Release()
    {
        if (hook is null) return null;
        Exception? disable = null, dispose = null;
        try { hook.Disable(); } catch (Exception error) { disable = error; }
        try { hook.Dispose(); hook = null; } catch (Exception error) { dispose = error; }
        return disable is not null && dispose is not null ? new AggregateException(disable, dispose) : disable ?? dispose;
    }

    public void Dispose()
    {
        disposed = true;
        Volatile.Write(ref capturing, false);
        memory.Clear();
        Interlocked.Exchange(ref pendingIntent, NoIntent);
        var error = Release();
        if (error is not null) LastError = error;
        State = AutoRefocusState.Disposed;
    }
}
