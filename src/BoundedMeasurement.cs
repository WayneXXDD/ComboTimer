namespace WayneComboTimer;

// A timed-out OS call is retained until it finishes; retries never spawn an unbounded backlog.
internal sealed class BoundedMeasurement
{
    private Task<double?>? pending;
    internal async Task<double?> Run(Func<Task<double?>> measure, TimeSpan timeout, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (pending is { IsCompleted: false }) return null;
        try
        {
            pending = measure();
            _ = pending.ContinueWith(t => { _ = t.Exception; },
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return await pending.WaitAsync(timeout, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return null; }
    }
}
