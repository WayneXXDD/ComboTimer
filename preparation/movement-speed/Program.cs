using System.Text.Json;
using WayneComboTimer.MovementPreparation;

int checks = 0;
void Check(bool value, string message)
{
    checks++;
    if (!value) throw new InvalidOperationException(message);
}
bool Near(float a, float b) => Math.Abs(a - b) < .00001f;

var defaults = new MovementSpeedSettings();
Check(!defaults.Enabled && defaults.Multiplier == 1, "New settings must preserve native speed.");
var roundTrip = JsonSerializer.Deserialize<MovementSpeedSettings>(
    JsonSerializer.Serialize(new MovementSpeedSettings { Enabled = true, Multiplier = 1.12f }))!;
Check(roundTrip.Enabled && Near(roundTrip.Multiplier, 1.12f), "Saved switch and multiplier must survive reload.");
foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0, -1, -10 })
    Check(MovementSpeedRules.Normalize(bad) == 1, "Invalid setting must fall back to native multiplier.");
Check(MovementSpeedRules.Normalize(20) == 10, "Upper bound must be enforced.");
Check(MovementSpeedRules.Normalize(.001f) == .01f, "Lower bound must be enforced.");
defaults.Multiplier = float.NaN;
defaults.Normalize();
Check(defaults.Multiplier == 1, "Settings normalization must be usable before saving.");

foreach (float original in new[] { .01f, .5f, 1f, 1.25f, 6f, 7.8f, 12f })
foreach (float factor in new[] { .5f, 1f, 1.05f, 1.12f, 1.5f, 2f, 10f })
    Check(Near(MovementSpeedRules.Apply(original, factor), original * factor),
        "The original native result must be multiplied without repeated compounding.");
Check(MovementSpeedRules.Apply(0, 2) == 0, "Native zero must remain zero.");
Check(MovementSpeedRules.Apply(-1, 2) == -1, "Native negative sentinel must remain unchanged.");
Check(float.IsNaN(MovementSpeedRules.Apply(float.NaN, 2)), "Native NaN must pass through.");
Check(float.IsPositiveInfinity(MovementSpeedRules.Apply(float.PositiveInfinity, 2)), "Native infinity must pass through.");
Check(MovementSpeedRules.Apply(float.MaxValue, 10) == float.MaxValue, "Overflow must fall back to the original result.");

int created = 0;
FakeHook? latest = null;
var core = new MovementSpeedCore(transform =>
{
    created++;
    return latest = new FakeHook(transform);
});
core.Update(false, 1.12f, true, false);
Check(created == 0 && core.State == MovementSpeedState.Disabled, "Disabled module must not install.");
core.Update(true, 1, true, false);
Check(created == 0 && core.State == MovementSpeedState.Identity, "Identity multiplier must not need a hook.");
core.Update(true, 1.12f, false, false);
Check(created == 0 && core.State == MovementSpeedState.WaitingForPlayer, "Login transition must wait without a hook.");
core.Update(true, 1.12f, true, true);
Check(created == 0 && core.State == MovementSpeedState.Conflict, "Conflicting source must block installation.");
core.Update(true, 1.12f, true, false);
var first = latest!;
Check(created == 1 && first.Enabled && core.State == MovementSpeedState.Active, "Ready module must install once.");
Check(Near(first.InvokeOriginalResult(6), 6 * 1.12f), "Adapter input must use the multiplier.");
core.Update(true, 1.5f, true, false);
Check(created == 1 && Near(first.InvokeOriginalResult(6), 9), "Editing value must reuse the live hook.");
for (int i = 0; i < 1000; i++)
{
    core.Update(true, 1.5f, true, false);
    Check(Near(first.InvokeOriginalResult(6), 9), "Steady updates must not compound or recreate.");
}
Check(created == 1, "Steady-state updates must not create hooks.");
core.Update(true, 1.5f, true, true);
Check(first.DisableCalls == 1 && first.DisposeCalls == 1 && core.Transform(6) == 6,
    "Conflict must stop applying and release the hook.");
core.Update(true, 1.5f, true, false);
Check(created == 2 && Near(core.Transform(6), 9), "Resolved context must allow a fresh hook.");
var second = latest!;
core.Update(true, 1.5f, false, false);
Check(second.DisposeCalls == 1 && core.Transform(6) == 6, "Logout must restore native math.");
core.Update(true, 1.5f, true, false);
var third = latest!;
core.Update(true, 1, true, false);
Check(third.DisposeCalls == 1 && core.Transform(6) == 6, "Returning to x1 must remove the hook.");
core.Update(true, 1.12f, true, false);
var fourth = latest!;
core.Dispose();
core.Dispose();
core.Update(true, 2, true, false);
Check(fourth.DisposeCalls == 1 && core.Transform(6) == 6 && core.State == MovementSpeedState.Disposed,
    "Disposal must be repeatable and prevent reinstallation.");

int failedCreates = 0;
var createFailure = new MovementSpeedCore(_ =>
{
    failedCreates++;
    throw new InvalidOperationException("Simulated missing signature.");
});
createFailure.Update(true, 1.12f, true, false);
createFailure.Update(true, 1.12f, true, false);
Check(failedCreates == 1 && createFailure.State == MovementSpeedState.Faulted &&
    createFailure.LastError is not null && createFailure.Transform(6) == 6,
    "Signature failure must preserve native math and avoid retrying each frame.");
createFailure.Update(false, 1.12f, true, false);
createFailure.Update(true, 1.12f, true, false);
Check(failedCreates == 2, "Explicit off/on must permit a retry.");
createFailure.Dispose();

FakeHook? failedHook = null;
var enableFailure = new MovementSpeedCore(transform =>
    failedHook = new FakeHook(transform) { FailEnable = true });
enableFailure.Update(true, 1.12f, true, false);
Check(enableFailure.State == MovementSpeedState.Faulted && failedHook!.DisposeCalls == 1 &&
    enableFailure.Transform(6) == 6, "Failed enable must release partial construction.");
enableFailure.Dispose();

FakeHook? cleanupHook = null;
var cleanupFailure = new MovementSpeedCore(transform =>
    cleanupHook = new FakeHook(transform) { FailDisable = true, FailDispose = true });
cleanupFailure.Update(true, 1.12f, true, false);
cleanupFailure.Update(false, 1.12f, true, false);
Check(cleanupFailure.State == MovementSpeedState.Faulted && cleanupFailure.Transform(6) == 6 &&
    cleanupFailure.LastError is AggregateException,
    "Cleanup errors must preserve native math and retain both failures.");
cleanupHook!.FailDisable = cleanupHook.FailDispose = false;
cleanupFailure.Update(false, 1.12f, true, false);
Check(cleanupFailure.State == MovementSpeedState.Disabled && cleanupHook.DisposeCalls == 2,
    "Failed disposal must remain reachable for a later cleanup retry.");
cleanupFailure.Dispose();

Console.WriteLine($"PASS: {checks} movement speed preparation checks.");
Console.WriteLine("Native signature binding and in-game validation are separate integration steps.");

internal sealed class FakeHook(Func<float, float> transform) : IMovementSpeedHook
{
    internal bool Enabled { get; private set; }
    internal bool FailEnable { get; set; }
    internal bool FailDisable { get; set; }
    internal bool FailDispose { get; set; }
    internal int DisableCalls { get; private set; }
    internal int DisposeCalls { get; private set; }
    internal float InvokeOriginalResult(float original) => transform(original);
    public void Enable()
    {
        if (FailEnable) throw new InvalidOperationException("Simulated enable failure.");
        Enabled = true;
    }
    public void Disable()
    {
        DisableCalls++;
        if (FailDisable) throw new InvalidOperationException("Simulated disable failure.");
        Enabled = false;
    }
    public void Dispose()
    {
        DisposeCalls++;
        if (FailDispose) throw new InvalidOperationException("Simulated dispose failure.");
        Enabled = false;
    }
}
