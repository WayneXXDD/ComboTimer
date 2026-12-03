using System.Diagnostics;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace WayneComboTimer;

internal sealed unsafe class AutoRefocusNativeHook : IAutoRefocusHook
{
    private readonly Hook<TargetSystem.Delegates.SetFocusTargetByObjectId> hook;
    private readonly Action<ulong> observed;

    internal AutoRefocusNativeHook(IGameInteropProvider interop, Action<ulong> observed)
    {
        this.observed = observed;
        nint address = (nint)TargetSystem.MemberFunctionPointers.SetFocusTargetByObjectId;
        if (address == 0) throw new InvalidOperationException("Focus target function is unresolved.");
        hook = interop.HookFromAddress<TargetSystem.Delegates.SetFocusTargetByObjectId>(address, Detour);
    }

    private void Detour(TargetSystem* target, GameObjectId id)
    {
        hook.Original(target, id);
        observed(id.Id);
    }

    public void Enable() => hook.Enable();
    public void Disable() => hook.Disable();
    public void Dispose() => hook.Dispose();
}

internal sealed unsafe class AutoRefocusController : IDisposable
{
    private readonly IDalamudPluginInterface pi;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly IPluginLog log;
    private readonly AutoRefocusSettings settings;
    private readonly Action changed;
    private readonly Func<bool?> query;
    private readonly AutoRefocusRuntime runtime;
    private DrModuleState source = DrModuleState.Unknown;
    private volatile bool sourceRequested = true;
    private long lastSourceCheck, lastError;
    private Exception? reportedError;
    private int retryRequested;
    private bool disposed, subscribed;
    internal bool Enabled => settings.Enabled;
    internal bool Blocked => source != DrModuleState.Clear;
    internal bool Faulted => runtime.LastError is not null;
    internal string? BlockReason => source switch
    {
        DrModuleState.Active => "DR / FDR 的 Auto Refocus 已啟用，Nexus 對應功能已自動關閉。",
        DrModuleState.Unknown => "無法確認 DR / FDR 的 Auto Refocus 狀態，Nexus 暫停此功能。",
        DrModuleState.Ambiguous => "同時載入多個 DR / FDR，無法確認 Auto Refocus 的來源狀態。",
        _ => null,
    };
    internal string Status => BlockReason ?? (runtime.State switch
    {
        AutoRefocusState.Active when runtime.RememberedId == 0 => "已啟用，等待你在副本中設定焦點目標。",
        AutoRefocusState.Active => "已記住焦點目標，消失後會等待同一個對象再次出現。",
        AutoRefocusState.WaitingForDuty => "只在副本中生效，目前等待角色或副本載入。",
        AutoRefocusState.Faulted => "此功能已暫停，詳細原因已寫入紀錄。可按重試並啟用。",
        AutoRefocusState.Disposed => "Auto Refocus 已卸載。",
        _ => "Auto Refocus 已關閉。",
    });

    internal AutoRefocusController(IDalamudPluginInterface pi, IClientState client, IObjectTable objects,
        ITargetManager targets, ICondition conditions, IGameInteropProvider interop, IPluginLog log,
        AutoRefocusSettings settings, Action changed)
    {
        this.pi = pi; this.client = client; this.objects = objects;
        this.conditions = conditions; this.log = log; this.settings = settings; this.changed = changed;
        var gate = pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
        query = () => gate.InvokeFunc("AutoRefocus");
        runtime = new(observed => new AutoRefocusNativeHook(interop, observed),
            () => Snapshot(targets.FocusTarget), id => Snapshot(objects.SearchById(id)), Restore);
    }

    private static RefocusObject? Snapshot(IGameObject? value)
        => value is null || value.Address == 0 || !AutoRefocusMemory.Valid(value.GameObjectId)
            ? null : new(value.GameObjectId, value.BaseId, (byte)value.ObjectKind);

    private static void Restore(ulong id)
    {
        var target = TargetSystem.Instance();
        if (target != null) target->SetFocusTargetByObjectId((GameObjectId)id);
    }

    private void OnTerritoryChanged(uint _) => runtime.Suspend();
    private void OnPluginsChanged(IActivePluginsChangedEventArgs _)
    { sourceRequested = true; runtime.Suspend(); }

    private void RefreshSources()
    {
        if (!sourceRequested && lastSourceCheck != 0 &&
            Stopwatch.GetElapsedTime(lastSourceCheck).TotalMilliseconds < 500) return;
        sourceRequested = false;
        lastSourceCheck = Stopwatch.GetTimestamp();
        int loaded = 0;
        foreach (var plugin in pi.InstalledPlugins)
            if (plugin.IsLoaded && DrModuleRules.IsSource(plugin.InternalName)) loaded++;
        bool? active = null; bool success = false;
        if (loaded == 1)
        {
            try { active = query(); success = true; }
            catch { }
        }
        source = DrModuleRules.Resolve(loaded, active, success);
    }

    internal void SetEnabled(bool value)
    {
        if (disposed || (value && Blocked)) return;
        if (value && Faulted) Interlocked.Exchange(ref retryRequested, 1);
        if (!value) runtime.Suspend();
        sourceRequested = true;
        if (settings.Enabled != value) { settings.Enabled = value; changed(); }
    }

    internal void Update()
    {
        if (disposed) return;
        try
        {
            if (!subscribed)
            {
                client.TerritoryChanged += OnTerritoryChanged;
                pi.ActivePluginsChanged += OnPluginsChanged;
                subscribed = true;
            }
            RefreshSources();
            if (source == DrModuleState.Active && settings.Enabled)
            { settings.Enabled = false; changed(); }
            if (Interlocked.Exchange(ref retryRequested, 0) != 0) runtime.Retry();

            bool ready = settings.Enabled && !Blocked && client.IsLoggedIn && objects.LocalPlayer is not null &&
                !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51];
            bool duty = false;
            if (ready)
            {
                var main = GameMain.Instance();
                duty = main != null && main->CurrentContentFinderConditionId != 0 &&
                    main->TerritoryLoadState == 2;
            }
            runtime.Update(settings.Enabled, ready, duty, Blocked, Environment.TickCount64);
            if (runtime.LastError is { } error)
            {
                if (settings.Enabled) { settings.Enabled = false; changed(); }
                Report(error);
            }
        }
        catch (Exception error)
        {
            runtime.Suspend();
            runtime.Update(false, false, false, true, Environment.TickCount64);
            if (settings.Enabled) { settings.Enabled = false; changed(); }
            Report(error);
        }
    }

    private void Report(Exception error)
    {
        if (ReferenceEquals(reportedError, error)) return;
        if (lastError != 0 && Stopwatch.GetElapsedTime(lastError).TotalSeconds < 10) return;
        reportedError = error;
        lastError = Stopwatch.GetTimestamp();
        log.Error(error, "Auto Refocus stopped; other Nexus features remain available.");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (subscribed)
        {
            client.TerritoryChanged -= OnTerritoryChanged;
            pi.ActivePluginsChanged -= OnPluginsChanged;
        }
        runtime.Dispose();
        if (runtime.LastError is { } error) log.Warning(error, "Could not fully clean up Auto Refocus.");
    }
}
