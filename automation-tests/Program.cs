using System.Text.Json;
using WayneComboTimer;

int checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new InvalidOperationException(message);
}

Check(!new AutoRefocusSettings().Enabled, "A new module must default to off.");
Check(!JsonSerializer.Deserialize<AutoRefocusSettings>("{}")!.Enabled,
    "Old configurations must not opt into the new native hook.");
Check(JsonSerializer.Deserialize<AutoRefocusSettings>(
    JsonSerializer.Serialize(new AutoRefocusSettings { Enabled = true }))!.Enabled,
    "The independent switch must survive reload.");

var a = new RefocusObject(0x400000012, 12612, 2);
var b = new RefocusObject(0x500000012, 12613, 2);
var memory = new AutoRefocusMemory();
foreach (ulong invalid in new[] { 0UL, AutoRefocusMemory.InvalidId, ulong.MaxValue })
    Check(!AutoRefocusMemory.Valid(invalid), "Invalid focus IDs must be rejected.");
Check(AutoRefocusMemory.Valid(a.Id), "All 64 bits of an object ID must be retained.");
memory.Observe(a);
Check(memory.DesiredId == a.Id && memory.Matches(a), "An existing manual focus must be remembered.");
Check(!memory.Matches(b), "A different object with the same low ID must never match.");
Check(!memory.Matches(a with { DataId = 123 }), "Reused IDs with different data must not match.");
Check(!memory.Matches(a with { Kind = 1 }), "Reused IDs with different object kinds must not match.");
memory.Observe(null);
Check(memory.DesiredId == a.Id, "An object disappearing must not erase the remembered focus.");
memory.Intent(AutoRefocusMemory.InvalidId);
memory.Observe(a);
Check(memory.DesiredId == 0 && !memory.Matches(a), "Manual clear must not be undone by a stale focus snapshot.");
memory.Intent(a.Id);
memory.Observe(a);
Check(memory.Matches(a), "An explicit new focus command may select the same object again.");
memory.Observe(b);
Check(memory.DesiredId == b.Id && memory.Matches(b), "A new current focus must take precedence.");
memory.Clear();
Check(memory.DesiredId == 0, "Zone, logout and disable resets must clear remembered identity.");

int creates = 0, restores = 0, reads = 0;
ulong restoredId = 0;
RefocusObject? focus = a;
RefocusObject? available = a;
Action<ulong>? publish = null;
FakeFocusHook? hook = null;
var runtime = new AutoRefocusRuntime(observed =>
{
    creates++; publish = observed;
    return hook = new FakeFocusHook();
}, () => { reads++; return focus; },
id => available is { } value && value.Id == id ? value : null,
id => { restores++; restoredId = id; publish!(id); });

runtime.Update(false, true, true, false, 0);
runtime.Update(true, false, true, false, 0);
runtime.Update(true, true, false, false, 0);
runtime.Update(true, true, true, true, 0);
Check(creates == 0 && restores == 0, "Disabled, unloaded, outside-duty or conflicting contexts must not install or restore.");
runtime.Update(true, true, true, false, 0);
Check(creates == 1 && hook!.Enabled && runtime.RememberedId == a.Id,
    "Enabling inside a duty must seed an already selected focus.");
int initialReads = reads;
foreach (long time in new long[] { 1, 50, 100, 200, 249 })
    runtime.Update(true, true, true, false, time);
Check(reads == initialReads, "Steady frames must not rescan targets before the poll deadline.");
focus = null; available = null;
runtime.Update(true, true, true, false, 250);
Check(restores == 0 && runtime.RememberedId == a.Id, "An absent object must be remembered without making a native call.");
available = b;
runtime.Update(true, true, true, false, 500);
Check(restores == 0, "An unrelated spawned object must not be focused.");
available = a with { DataId = 12613 };
runtime.Update(true, true, true, false, 750);
Check(restores == 0, "An object ID reused for different data must not be focused.");
available = a;
runtime.Update(true, true, true, false, 1000);
Check(restores == 1 && restoredId == a.Id, "The same returning object must be restored.");
runtime.Update(true, true, true, false, 1001);
runtime.Update(true, true, true, false, 1100);
runtime.Update(true, true, true, false, 1249);
Check(restores == 1, "The module's own setter callback must not trigger an every-frame retry if the game rejects focus.");
runtime.Update(true, true, true, false, 1250);
Check(restores == 2, "A failed focus may be retried at the bounded poll interval.");
publish!(AutoRefocusMemory.InvalidId);
runtime.Update(true, true, true, false, 1251);
runtime.Update(true, true, true, false, 1501);
Check(runtime.RememberedId == 0 && restores == 2, "Manual cancellation must stop restoring even while the object remains available.");
publish!(b.Id); focus = b; available = b;
runtime.Update(true, true, true, false, 1502);
Check(runtime.RememberedId == b.Id && restores == 2, "A manual change must be remembered without overriding the current focus.");
focus = null;
runtime.Update(true, true, true, false, 1752);
Check(restores == 3 && restoredId == b.Id, "After a manual change only the new object may be restored.");
focus = a;
runtime.Update(true, true, true, false, 2002);
Check(runtime.RememberedId == a.Id && restores == 3, "A focus set directly by another plugin must remain authoritative.");
focus = null; available = a;
runtime.Suspend();
publish!(a.Id);
runtime.Update(true, true, true, false, 2252);
Check(runtime.RememberedId == 0 && restores == 3, "A territory reset must discard old identity and ignore suspended callbacks.");
focus = a;
runtime.Update(true, true, true, false, 2502);
runtime.Update(true, false, true, false, 2503);
Check(hook!.DisposeCalls == 1 && runtime.RememberedId == 0, "Logout or loading must release the hook and remembered target.");
focus = null;
runtime.Update(true, true, true, false, 2800);
Check(creates == 2 && restores == 3, "A new session must not restore an object from before logout.");
focus = a; publish!(a.Id);
runtime.Update(true, true, true, false, 2801);
runtime.Update(true, true, true, true, 2802);
Check(runtime.RememberedId == 0 && !hook!.Enabled, "Source conflict must release ownership and clear memory.");
runtime.Update(true, true, true, false, 3000);
var lastHook = hook!;
runtime.Dispose(); runtime.Dispose();
runtime.Update(true, true, true, false, 4000);
Check(lastHook.DisposeCalls == 1 && runtime.State == AutoRefocusState.Disposed,
    "Disposal must be repeatable and prevent reinstallation.");
Check(focus == a, "Disabling or unloading must leave the user's current focus intact.");

int failedCreates = 0;
var missing = new AutoRefocusRuntime(_ =>
{
    failedCreates++;
    throw new InvalidOperationException("Simulated unresolved focus function.");
}, () => a, _ => a, _ => throw new Exception("Must not restore"));
missing.Update(true, true, true, false, 0);
missing.Update(true, true, true, false, 10);
missing.Update(true, true, true, false, 1000);
Check(failedCreates == 1 && missing.LastError is not null && missing.State == AutoRefocusState.Faulted,
    "A missing native function must latch failure instead of retrying every frame.");
missing.Retry();
missing.Update(true, true, true, false, 2000);
Check(failedCreates == 2, "Explicit retry may attempt native creation again.");
missing.Dispose();

var failedEnableHook = new FakeFocusHook { FailEnable = true };
var failedEnable = new AutoRefocusRuntime(_ => failedEnableHook, () => a, _ => a, _ => { });
failedEnable.Update(true, true, true, false, 0);
Check(failedEnable.State == AutoRefocusState.Faulted && failedEnableHook.DisposeCalls == 1,
    "An enable failure must clean up the partial hook.");
failedEnable.Dispose();

var failedCleanupHook = new FakeFocusHook { FailDisable = true, FailDispose = true };
int cleanupCreates = 0;
var cleanup = new AutoRefocusRuntime(_ =>
{
    cleanupCreates++;
    return cleanupCreates == 1 ? failedCleanupHook : new FakeFocusHook();
}, () => a, _ => a, _ => { });
cleanup.Update(true, true, true, false, 0);
cleanup.Update(false, true, true, false, 1);
Check(cleanup.LastError is AggregateException && failedCleanupHook.DisposeCalls == 1,
    "Both cleanup errors must be retained.");
cleanup.Update(false, true, true, false, 2);
Check(failedCleanupHook.DisposeCalls == 1, "Failed cleanup must be throttled rather than attempted every frame.");
cleanup.Retry();
cleanup.Update(true, true, true, false, 3);
Check(cleanupCreates == 1 && cleanup.State == AutoRefocusState.Faulted,
    "An incompletely removed hook must never be reused or duplicated after retry.");
failedCleanupHook.FailDisable = failedCleanupHook.FailDispose = false;
cleanup.Retry();
cleanup.Update(true, true, true, false, 4);
Check(cleanupCreates == 2 && cleanup.LastError is null,
    "Successful cleanup must allow a fresh disabled hook to be created.");
cleanup.Dispose();

var failedReadHook = new FakeFocusHook();
var failedRead = new AutoRefocusRuntime(_ => failedReadHook,
    () => throw new InvalidOperationException("Simulated invalid object snapshot."), _ => a, _ => { });
failedRead.Update(true, true, true, false, 0);
Check(failedRead.State == AutoRefocusState.Faulted && failedReadHook.DisposeCalls == 1,
    "Snapshot failures must stop this module and release its hook.");
failedRead.Dispose();

Check(DrModuleRules.IsSource("DailyRoutines") && DrModuleRules.IsSource("FuckDailyRoutines") &&
    !DrModuleRules.IsSource("Other"), "Only the supplied DR/FDR source identities should participate in conflict checks.");
Check(DrModuleRules.Resolve(0, null, false) == DrModuleState.Clear, "No source must not block the module.");
Check(DrModuleRules.Resolve(1, false, true) == DrModuleState.Clear, "A disabled source module must not block Nexus.");
Check(DrModuleRules.Resolve(1, true, true) == DrModuleState.Active, "An enabled source module must block Nexus.");
Check(DrModuleRules.Resolve(1, null, true) == DrModuleState.Unknown, "Unknown provider results must not mean disabled.");
Check(DrModuleRules.Resolve(1, false, false) == DrModuleState.Unknown, "Failed IPC must fail closed.");
Check(DrModuleRules.Resolve(2, false, true) == DrModuleState.Ambiguous, "Two shared IPC providers must not be trusted.");

Console.WriteLine($"PASS: {checks} Auto Refocus identity, manual control, polling, lifecycle and conflict checks.");
Console.WriteLine("Native delegate and pointer bindings are compiled against Dalamud API 15; in-game validation remains required.");

internal sealed class FakeFocusHook : IAutoRefocusHook
{
    internal bool Enabled { get; private set; }
    internal bool FailEnable { get; set; }
    internal bool FailDisable { get; set; }
    internal bool FailDispose { get; set; }
    internal int DisposeCalls { get; private set; }
    public void Enable()
    {
        if (FailEnable) throw new InvalidOperationException("Simulated enable failure");
        Enabled = true;
    }
    public void Disable()
    {
        if (FailDisable) throw new InvalidOperationException("Simulated disable failure");
        Enabled = false;
    }
    public void Dispose()
    {
        DisposeCalls++;
        if (FailDispose) throw new InvalidOperationException("Simulated dispose failure");
        Enabled = false;
    }
}
