using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace WayneComboTimer;

internal sealed class MovementSpeedNativeHook : IMovementSpeedHook
{
    // Recovered from the user's FDR AutoSpeedMultiplier string table, offset 17190.
    internal const string Signature =
        "40 57 48 83 EC ?? 48 8B F9 48 8B 49 ?? 48 8B 01 FF 90 ?? ?? ?? ?? 48 85 C0 75";
    private delegate float CalculateSpeed(nint argument);
    private readonly Hook<CalculateSpeed> hook;
    private readonly Func<float, float> transform;

    internal MovementSpeedNativeHook(IGameInteropProvider interop, ISigScanner scanner,
        Func<float, float> transform)
    {
        this.transform = transform;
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

internal sealed class MovementSpeedController : IDisposable
{
    private readonly IDalamudPluginInterface pi;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly IPluginLog log;
    private readonly MovementSpeedSettings settings;
    private readonly Action changed;
    private readonly Action<string> print;
    private readonly Func<bool?> probeDr;
    private readonly MovementSpeedCore core;
    private readonly MovementSpeedSession session = new();
    private readonly MovementSpeedFeedback feedback = new();
    private bool territoryFeedback;
    private long lastFeedbackError;
    private MovementSpeedSource source;
    private bool disposed, wasReady, inCombat, inDuty;
    private volatile bool sourceRequested = true;
    private int retryRequested;
    private long lastSourceCheck, lastUpdateError;
    private string? updateError;
    private Exception? lastReportedError;
    internal float SelectedMultiplier { get; private set; } = 1f;
    internal float EffectiveMultiplier => MovementSpeedFeedback.Effective(core.State, SelectedMultiplier);
    internal bool Enabled => settings.Enabled;
    internal bool Blocked => source != MovementSpeedSource.Clear;
    internal bool HasTemporary => session.Temporary.HasValue;
    internal bool Faulted => core.State == MovementSpeedState.Faulted || updateError is not null;
    private bool excluded => session.Excluded;
    internal uint CurrentTerritory => wasReady && !session.Pending && client.IsLoggedIn &&
        !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51] ? session.Territory : 0;

    internal void ExclusionsChanged()
    {
        session.RefreshExclusions(settings);
        if (session.Excluded) core.Suspend();
        changed();
    }

    internal string Mode => excluded ? "地圖黑名單" : session.Profile(inCombat, inDuty) switch
    {
        MovementSpeedProfile.Temporary => "臨時指定",
        MovementSpeedProfile.Duty => "任務內",
        MovementSpeedProfile.Combat => "戰鬥中",
        _ => "預設",
    };
    internal string? BlockReason => source switch
    {
        MovementSpeedSource.Active => "DR / FDR 的 Movement Speed 已啟用，Nexus 對應功能已自動關閉。",
        MovementSpeedSource.Unknown => "無法確認 DR / FDR 的移速模組狀態，Nexus 移速暫停。請先確認來源模組已關閉。",
        MovementSpeedSource.Ambiguous => "同時載入多個 DR / FDR，無法分辨共用的移速狀態，Nexus 移速暫停。",
        _ => null,
    };

    internal const string ExcludedStatus = "當前地圖在黑名單內，使用遊戲原速。臨時倍率不生效。";
    internal const string AppliedStatus = "移速倍率已套用。";

    internal string Status => BlockReason ?? updateError ?? (core.State switch
    {
        MovementSpeedState.Disabled => "移速功能已關閉，使用遊戲原本的速度。",
        MovementSpeedState.Identity when excluded => ExcludedStatus,
        MovementSpeedState.Identity => "目前為 1.00 倍，使用遊戲原本的速度計算。",
        MovementSpeedState.WaitingForPlayer => "等待角色載入，之後會依設定繼續套用。",
        MovementSpeedState.Active => AppliedStatus,
        MovementSpeedState.Faulted => "移速掛鉤啟用或清理失敗，已停止套用。可按重試，詳細原因已寫入紀錄。",
        MovementSpeedState.Disposed => "移速功能已卸載。",
        _ => "移速功能暫停。",
    });

    internal MovementSpeedController(IDalamudPluginInterface pi, IClientState client,
        IObjectTable objects, ICondition conditions, IGameInteropProvider interop, ISigScanner scanner,
        IPluginLog log, MovementSpeedSettings settings, Action changed, Action<string> print)
    {
        this.pi = pi; this.client = client; this.objects = objects; this.conditions = conditions;
        this.log = log; this.settings = settings; this.changed = changed; this.print = print;
        var gate = pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
        Func<string,bool?> check = name => gate.InvokeFunc(name);
        probeDr = () => DrLookup.Query("AutoSpeedMultiplier", check);
        core = new(transform => new MovementSpeedNativeHook(interop, scanner, transform));
        client.TerritoryChanged += OnTerritoryChanged;
        client.Login += OnLogin;
        client.Logout += OnLogout;
        pi.ActivePluginsChanged += OnPluginsChanged;
    }

    private void OnLogin() => OnTerritoryChanged(0);
    private void OnLogout(int type, int code) => OnTerritoryChanged(0);

    private void OnTerritoryChanged(uint territory)
    {
        session.RequestZone(territory);
        sourceRequested = true;
        core.Suspend();
    }

    private void OnPluginsChanged(IActivePluginsChangedEventArgs _)
    {
        sourceRequested = true;
        core.Suspend();
    }

    private void RefreshSources(bool force = false)
    {
        if (!force && !sourceRequested && lastSourceCheck != 0 &&
            Stopwatch.GetElapsedTime(lastSourceCheck).TotalMilliseconds < 500) return;
        sourceRequested = false;
        lastSourceCheck = Stopwatch.GetTimestamp();
        int loaded = 0;
        foreach (var plugin in pi.InstalledPlugins)
            if (plugin.IsLoaded && MovementSpeedConflicts.IsSource(plugin.InternalName)) loaded++;
        bool? active = null;
        bool success = false;
        if (loaded == 1)
        {
            try { active = probeDr(); success = true; }
            catch { /* A provider may be between initialization and unloading. */ }
        }
        source = MovementSpeedConflicts.Resolve(loaded, active, success);
    }

    // Called on the framework thread; native callbacks only read Core's published scalars.
    internal void Update(bool suppressNotification = false)
    {
        if (disposed) return;
        try { UpdateCore(); }
        catch (Exception error)
        {
            core.Suspend();
            core.Update(false, 1, false, true);
            session.Clear();
            updateError = "移速更新失敗，功能已關閉；其他 Nexus 功能繼續運作。";
            if (settings.Enabled) { settings.Enabled = false; changed(); }
            if (lastUpdateError == 0 || Stopwatch.GetElapsedTime(lastUpdateError).TotalSeconds >= 10)
            { lastUpdateError = Stopwatch.GetTimestamp(); log.Error(error, "Movement Speed update failed and was disabled."); }
            return;
        }
        ReportSpeedChange(suppressNotification);
    }

    private unsafe void UpdateCore()
    {
        if (session.ConsumeZone(settings)) territoryFeedback = !session.NeedsZone;
        RefreshSources();
        if (source == MovementSpeedSource.Active && settings.Enabled)
        {
            settings.Enabled = false;
            session.Clear();
            changed();
            log.Warning("Movement Speed disabled because the DR/FDR source module is enabled.");
        }
        bool loggedIn = client.IsLoggedIn;
        bool ready = loggedIn && objects.LocalPlayer is not null &&
            !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51];
        var main = ready ? GameMain.Instance() : null;
        ready = ready && main != null && main->TerritoryLoadState == 2;
        // Loading pauses application, but only logout/territory changes clear a temporary macro.
        // A brief between-areas flag without a territory event must not discard the macro.
        if (!loggedIn) session.Clear();
        // Only bootstrap when loading mid-zone or receiving an event without an ID.
        if (ready && session.NeedsZone) session.Bind(settings, client.TerritoryType);
        wasReady = ready = ready && !session.NeedsZone && !session.Pending;
        inCombat = conditions[ConditionFlag.InCombat];
        inDuty = ready && MovementSpeedContext.IsDuty(client.IsPvPExcludingDen,
            conditions[ConditionFlag.BoundByDuty] || conditions[ConditionFlag.BoundByDuty56] ||
            conditions[ConditionFlag.BoundByDuty95], main->CurrentContentFinderConditionId != 0);
        SelectedMultiplier = session.SelectForZone(settings, inCombat, inDuty, ready);
        if (Volatile.Read(ref retryRequested) != 0 && Interlocked.Exchange(ref retryRequested, 0) != 0)
        { updateError = null; core.Update(false, 1, ready, false); }
        core.Update(settings.Enabled, SelectedMultiplier, ready, Blocked);
        if (core.LastError is { } error && !ReferenceEquals(lastReportedError, error))
        {
            lastReportedError = error;
            log.Error(error, "Movement Speed suspended; native speed is passed through.");
        }
    }

    private void ReportSpeedChange(bool suppress)
    {
        var change = feedback.Observe(wasReady, EffectiveMultiplier, settings.NotifyChat, suppress);
        bool transitioned = territoryFeedback;
        if (wasReady) territoryFeedback = false;
        if (change is not { } value) return;
        string reason = core.State switch
        {
            MovementSpeedState.Faulted => "掛鉤異常，已暫停",
            MovementSpeedState.Conflict => "來源衝突或狀態未確認，已暫停",
            MovementSpeedState.Disabled when source == MovementSpeedSource.Active => "DR / FDR 已啟用，已關閉",
            MovementSpeedState.Disabled => "已關閉",
            _ when excluded => Mode,
            _ => transitioned ? "切換區域，恢復自動" : Mode,
        };
        try { print(MovementSpeedFeedback.Message(value, reason)); }
        catch (Exception error)
        {
            // Chat delivery must not disable a working speed module or retry every frame.
            if (lastFeedbackError == 0 || Stopwatch.GetElapsedTime(lastFeedbackError).TotalSeconds >= 10)
            {
                lastFeedbackError = Stopwatch.GetTimestamp();
                log.Warning(error, "Could not print the Movement Speed change notification.");
            }
        }
    }

    internal bool SetEnabled(bool enabled)
    {
        if (disposed) return false;
        if (enabled)
        {
            RefreshSources(true);
            if (Blocked) { core.Suspend(); return false; }
            if (Faulted) RequestRetry();
        }
        else
        {
            session.Clear();
            core.Suspend();
        }
        if (settings.Enabled != enabled) { settings.Enabled = enabled; changed(); }
        return true;
    }

    internal void RequestRetry() => Interlocked.Exchange(ref retryRequested, 1);
    internal void ClearTemporary() => session.Clear();

    internal void HandleCommand(string arguments)
    {
        if (disposed) return;
        var command = MovementSpeedCommands.Parse(arguments);
        switch (command.Kind)
        {
            case SpeedCommandKind.Help:
                print("/ctspeed <倍率> : 臨時切換；跨區清除。1 = 遊戲原本速度。");
                print("/ctspeed auto : 回到預設 / 戰鬥 / 任務內判斷；on / off / toggle : 開關；status : 狀態。");
                return;
            case SpeedCommandKind.Invalid:
                print("倍率請輸入 0.01 至 10.00 的數字。0 或 auto 回到自動判斷。");
                return;
            case SpeedCommandKind.Status:
                Update(suppressNotification: true); PrintStatus(); return;
            case SpeedCommandKind.Off:
                SetEnabled(false); break;
            case SpeedCommandKind.Toggle:
                if (!SetEnabled(!settings.Enabled)) { print(BlockReason!); return; }
                break;
            case SpeedCommandKind.On:
                if (!SetEnabled(true)) { print(BlockReason!); return; }
                break;
            case SpeedCommandKind.Auto:
                if (!SetEnabled(true)) { print(BlockReason!); return; }
                session.Clear();
                break;
            case SpeedCommandKind.Temporary:
                if (session.Pending || session.NeedsZone) Update(suppressNotification: true);
                if (session.Excluded)
                {
                    print("當前地圖在移速黑名單內，維持遊戲原速。未套用臨時倍率。");
                    return;
                }
                if (!SetEnabled(true)) { print(BlockReason!); return; }
                session.SetTemporary(command.Value);
                break;
        }
        // Explicit commands already print one status line; advance the feedback baseline quietly.
        Update(suppressNotification: true);
        PrintStatus();
    }

    private void PrintStatus()
    {
        string factor = MovementSpeedFeedback.Factor(EffectiveMultiplier);
        print($"{Mode}: {factor}x. {Status}");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        client.TerritoryChanged -= OnTerritoryChanged;
        client.Login -= OnLogin;
        client.Logout -= OnLogout;
        pi.ActivePluginsChanged -= OnPluginsChanged;
        session.Clear();
        core.Dispose();
        if (core.LastError is { } error && !ReferenceEquals(lastReportedError, error))
            log.Warning(error, "Could not fully clean up Movement Speed.");
    }
}
