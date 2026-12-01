using System.Diagnostics;

namespace WayneComboTimer;

// One display failure must not prevent another display's update or cleanup.
internal sealed class ModuleExecutionGuard(Action<int, Exception> report, Func<double>? clock = null)
{
    private readonly double[] retryAfter = new double[7];
    private readonly bool[] failed = new bool[7];
    private double Now => clock?.Invoke() ?? Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    internal bool Failed(int index) => failed[index];
    internal bool CanRun(int index) => !failed[index] || Now >= retryAfter[index];
    internal void Fail(int index, Exception error)
    {
        failed[index] = true; retryAfter[index] = Now + 10; report(index, error);
    }
    internal void Clear(int index) { failed[index] = false; retryAfter[index] = 0; }
    internal bool Run(int index, Action action, Action? cleanup = null)
    {
        if (!CanRun(index)) return false;
        try
        {
            action();
            Clear(index);
            return true;
        }
        catch (Exception error)
        {

            try { cleanup?.Invoke(); }
            catch (Exception cleanupError) { error = new AggregateException(error, cleanupError); }
            Fail(index, error);
            return false;
        }
    }
}
