using System.Diagnostics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

public sealed unsafe class Plugin : IDalamudPlugin
{
    private static readonly string[] Hosts = ["_ParameterWidget", "_ScreenText", "_EnemyList",
        "_TargetInfo", "_TargetInfoMainTarget", "_TargetInfoBuffDebuff", "_FocusTargetInfo"];
    private readonly IDalamudPluginInterface pi;
    private readonly IAddonLifecycle lifecycle;
    private readonly IGameGui gui;
    private readonly IObjectTable objects;
    private readonly ITargetManager targets;
    private readonly ICondition conditions;
    private readonly IClientState client;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly Configuration config;
    private readonly TimerLogic timer;
    private readonly HudText hud;
    private readonly ComboHintTracker nextCombo;
    private readonly PersonalDebuffs personal = new();
    private readonly EnemyStatuses statuses;
    private readonly EnemyHp enemyHp;
    private readonly ModuleExecutionGuard execution;
    private PingMonitor.Reading? lastPingStatus;
    private readonly PingWorldCache pingWorld = new();
    private readonly bool[] previousModuleState = new bool[7];
    private readonly DistanceDisplay distances;
    private readonly StatisticsDisplay statistics;
    private readonly SettingsUi settings;
    private readonly ObjectScaleController objectScale;
    private readonly MovementSpeedController movementSpeed;
    private readonly UiEnhancementController uiEnhancements;
    private readonly RoutineToolsController routines;
    private readonly SecretController secret;
    private readonly CameraZoomController cameraZoom;
    private readonly FateFarmController fateFarm;
    private readonly FateSupportController fateSupport;
    private readonly NexusTools tools;
    private readonly FateItemSubmit itemSubmit;
    private readonly bool speedCommandRegistered;
    private readonly bool fateCommandRegistered;
    private readonly Action placementChanged;
    private readonly bool[] originalLoaded = new bool[7];
    private readonly SourceConflictGuard sourceGuard;
    private volatile bool sourceCheckRequested;
    private bool dirty;
    private long lastSave;
    private long lastSourceCheck;
    private long lastError;

    public Plugin(IDalamudPluginInterface pi, IDataManager data, IObjectTable objects, IClientState client,
        ICondition conditions, IGameGui gameGui, IAddonLifecycle lifecycle, IFramework framework,
        ICommandManager commands, IPluginLog log, ITargetManager targets, IDtrBar dtr, ITextureProvider textures, IGameInteropProvider interop, ISigScanner scanner, IChatGui chat, IKeyState keys, IAgentLifecycle agentLifecycle, IDutyState dutyState, IToastGui toast,
        IFateTable fates, IPlayerState playerState, IPartyList party, IContextMenu contextMenus)
    {
        this.pi = pi; this.objects = objects; this.client = client; this.conditions = conditions;
        gui = gameGui; this.lifecycle = lifecycle; this.framework = framework; this.commands = commands;
        this.log = log; this.targets = targets;
        config = Configuration.Load(pi, log);
        timer = new(data);
        nextCombo = new(data);
        try { nextCombo.Preload(); }
        catch (Exception error) { log.Warning(error, "Next-combo metadata preload failed; display updates will retry with module isolation."); }
        hud = new(textures);
        statuses = new(data);
        enemyHp = new();
        execution = new((module, error) => log.Error(error, "{Module} display failed; other modules remain active.", SettingsUi.Names[module]));
        distances = new(gui, targets, objects);
        var configRoot = pi.ConfigDirectory.Parent?.FullName;
        ConfigureDrLookup();
        var drDirectory = configRoot is null ? null : Path.Combine(configRoot, "DailyRoutines");
        try
        {
            if (DrScaleImport.TryAutomatic(config.ObjectScale, drDirectory)) MarkChanged();
        }
        catch (Exception error) { log.Warning(error, "DR size-rule import could not complete; existing settings remain available."); }
        sourceGuard = new(configRoot is null ? null : Path.Combine(configRoot, "SimpleTweaksPlugin.json"));
        objectScale = new(pi, objects, targets, framework, client, conditions, interop, log,
            message => chat.Print("[Nexus HUD] " + message));
        movementSpeed = new(pi, client, objects, conditions, interop, scanner, log,
            config.MovementSpeed, MarkChanged, message => chat.Print("[Nexus HUD] " + message));
        if (ImeConfigImport.ReadOnce(config.Ime, configRoot)) MarkChanged();
        uiEnhancements = new(pi, lifecycle, gui, log, config.DyePreview, config.Ime, MarkChanged);
        routines = new(pi, data, client, objects, conditions, keys, gui, lifecycle, agentLifecycle, dutyState, interop, scanner,
            log, chat, toast, config.RoutineTools, MarkChanged, configRoot);
        secret = new(data, client, objects, conditions, interop, scanner, log, config.Secret, MarkChanged);
        cameraZoom = new(pi, client, objects, conditions, scanner, log, config.CameraZoom, MarkChanged);
        var fateGame = new FateGame(data, objects, playerState, fates);
        fateSupport = new(config.FateFarm.Support, fateGame, client, data, objects, targets, conditions, gameGui, party, interop, scanner, log, chat);
        itemSubmit = new(config.FateFarm.Support, gameGui, data, client, conditions, keys, pi, log);
        fateFarm = new(pi, fateGame, objects, client, conditions, targets, commands, log, config.FateFarm, fateSupport, itemSubmit);
        tools = new(config.Independent ??= new(), pi, objects, client, gameGui, commands, chat, data, conditions, targets, fates, MarkChanged, drDirectory, log, framework, keys, fateSupport, config.FateFarm.Support, interop, scanner, textures, contextMenus);
        tools.Start();
        settings = new(pi, config, log, ConflictReason, MarkChanged, ModuleStatus,
            new ObjectScaleUi(config.ObjectScale, objectScale, MarkChanged, drDirectory),
            new MovementSpeedUi(config.MovementSpeed, movementSpeed, MarkChanged, data),
            new UiEnhancementUi(uiEnhancements, config.Ime, MarkChanged),
            new RoutineToolsUi(config.RoutineTools, routines, data, MarkChanged),
            new SecretUi(config.Secret, secret, MarkChanged),
            new CameraZoomUi(config.CameraZoom, cameraZoom, MarkChanged),
            new FateFarmUi(config.FateFarm, fateFarm, pi, MarkChanged, RunFateAction),
            new FateSupportUi(config.FateFarm.Support, fateSupport, itemSubmit, MarkChanged, RunFateAction)) { Tools = tools };
        tools.OpenToolsPage=settings.Open;
        placementChanged = MarkChanged;
        statistics = new(dtr, pi, settings.Open, MarkChanged);
        CheckSources();
        lifecycle.RegisterListener(AddonEvent.PreDraw, Hosts, OnDrawHud);
        lifecycle.RegisterListener(AddonEvent.PreDraw, new string[]{"SelectString","Talk"}, tools.BeforeEntryDraw);
        lifecycle.RegisterListener(AddonEvent.PreRequestedUpdate, "ItemDetail", tools.BeforeShop);
        lifecycle.RegisterListener(AddonEvent.PostRequestedUpdate, "ItemDetail", tools.AfterShop);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, Hosts, OnFinalizeHud);
        lifecycle.RegisterListener(AddonEvent.PostSetup, "Request", itemSubmit.OnRequestOpened);
        framework.Update += OnFramework;
        pi.ActivePluginsChanged += OnActivePluginsChanged;
        pi.UiBuilder.Draw += Draw;
        pi.UiBuilder.OpenConfigUi += OpenSettings;
        pi.UiBuilder.OpenMainUi += OpenSettings;
        commands.AddHandler("/ct", new CommandInfo((_, _) => OpenSettings())
            { HelpMessage = "開啟 Nexus HUD 設定。" });
        speedCommandRegistered = commands.AddHandler("/ctspeed", new CommandInfo(OnSpeedCommand)
            { HelpMessage = "Nexus 移速: /ctspeed <倍率|auto|on|off|toggle|status>。臨時倍率跨區清除。" });
        if (!speedCommandRegistered) log.Warning("The /ctspeed command is already registered; Movement Speed remains available in settings.");
        fateCommandRegistered = commands.AddHandler("/ctfate", new CommandInfo((_, arguments) =>
            RunFateAction(() =>
            {
                switch (arguments.Trim().ToLowerInvariant())
                {
                    case "recover":
                        if (!config.FateFarm.Support.RecoverDuty)
                        { chat.Print("[Nexus HUD] 請先啟用 Fate 裡的進入並退出副本"); return; }
                        fateSupport.TryDuty(false, Environment.TickCount64);
                        chat.Print("[Nexus HUD] " + fateSupport.DutyStatus);
                        return;
                    case "line":
                        if (!config.FateFarm.Support.SwitchInstance)
                        { chat.Print("[Nexus HUD] 請先啟用 Fate 裡的快速切換分流"); return; }
                        fateSupport.TrySwitch(0, false, Environment.TickCount64);
                        chat.Print("[Nexus HUD] " + fateSupport.InstanceStatus);
                        return;
                    case var line when line.StartsWith("line ", StringComparison.Ordinal)
                        && int.TryParse(line.AsSpan(5), out int instance) && instance is >= 1 and <= 9:
                        if (!config.FateFarm.Support.SwitchInstance)
                        { chat.Print("[Nexus HUD] 請先啟用 Fate 裡的快速切換分流"); return; }
                        fateSupport.TrySwitch(instance, false, Environment.TickCount64);
                        chat.Print("[Nexus HUD] " + fateSupport.InstanceStatus);
                        return;
                    case "start": fateFarm.Start(); break;
                    case "stop": fateFarm.Stop("已手動停止"); break;
                    case "toggle": fateFarm.Toggle(); break;
                    case "status": break;
                    case "": settings.Open(FeatureCategories.AutoFate); return;
                    default: chat.Print("[Nexus HUD] /ctfate start | stop | toggle | status | recover | line [1-9]"); return;
                }
                chat.Print("[Nexus HUD] Auto FATE: " + fateFarm.Status);
            }))
            { HelpMessage = "Auto FATE: /ctfate [start|stop|toggle|status|recover|line [1-9]]" });
    }

    private void RunFateAction(Action action)
    {
        _ = framework.RunOnFrameworkThread(action).ContinueWith(
            task => log.Error(task.Exception, "Auto FATE command failed."),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private void OnSpeedCommand(string command, string arguments)
    {
        try
        {
            var pending = framework.RunOnFrameworkThread(() => movementSpeed.HandleCommand(arguments));
            _ = pending.ContinueWith(task => log.Error(task.Exception, "Movement Speed command failed."),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
        catch (Exception error) { Report(error); }
    }

    private void MarkChanged() => dirty = true;
    private void OpenSettings() => settings.Open();
    private bool Active(int module) => config.Modules[module] && !originalLoaded[module];

    private void OnActivePluginsChanged(IActivePluginsChangedEventArgs _) => sourceCheckRequested = true;

    private string? ConflictReason(int module)
    {
        if (!originalLoaded[module]) return null;
        if (module == 0)
            return sourceGuard.SimpleStateUnknown
                ? "無法確認 SimpleTweaks 的 Combo Timer 開關，已停用整合版連段倒數以避免衝突。"
                : "SimpleTweaks 的 Combo Timer 已啟用，整合版連段倒數已自動關閉。";
        return SettingsUi.Names[module] + " 原插件已啟用，整合版對應功能已自動關閉。";
    }

    private void CheckSources()
    {
        var blocked = sourceGuard.Detect(pi.InstalledPlugins.Select(p => (p.InternalName, p.IsLoaded)));
        Array.Copy(blocked, originalLoaded, originalLoaded.Length);
        if (SourceConflictGuard.DisableModules(config.Modules, blocked))
        {
            config.EnemyDebuffs.Enabled = config.Modules[2];
            config.Fps.Enable = config.Modules[5];
            MarkChanged();
            log.Warning("Disabled conflicting integrated modules: {Modules}",
                string.Join(", ", Enumerable.Range(0, blocked.Length).Where(i => blocked[i]).Select(i => SettingsUi.Names[i])));
        }
        lastSourceCheck = Stopwatch.GetTimestamp();
    }

    private string? ModuleStatus(int module)
        => execution.Failed(module)
            ? "此功能剛才發生錯誤，已暫停並會自動重試；詳細原因已寫入紀錄。"
            : module == 1 ? enemyHp.Status : module == 4 ? personal.Status : null;

    private bool BeginModule(int module)
    {
        bool active = Active(module);
        if (previousModuleState[module] != active)
        { execution.Clear(module); previousModuleState[module] = active; }
        return execution.CanRun(module);
    }

    private void ModuleFailed(int module, Exception error)
    {
        try { CleanupModule(module); }
        catch (Exception cleanupError) { error = new AggregateException(error, cleanupError); }
        execution.Fail(module, error);
    }

    private void ConfigureDrLookup()
    {
        int count = 0;
        bool verified = false;
        foreach (var plugin in pi.InstalledPlugins)
        {
            if (!plugin.IsLoaded || !DrModuleRules.IsSource(plugin.InternalName)) continue;
            count++;
            verified = plugin.InternalName == "DailyRoutines" && plugin.Version?.ToString() == "2.3.2.0";
        }
        verified &= count == 1;
        if (verified != DrLookup.Current || sourceCheckRequested)
            DrLookup.Configure(verified, verified && pi.ConfigDirectory.Parent is { } root
                ? Path.Combine(root.FullName, "DailyRoutines.json") : null);
    }

    private void OnFramework(IFramework _)
    {
        if (sourceCheckRequested || Stopwatch.GetElapsedTime(lastSourceCheck).TotalSeconds >= 1)
        {
            try { ConfigureDrLookup(); }
            catch (Exception e) { DrLookup.Configure(false, null); Report(e); }
        }
        try { movementSpeed.Update(); }
        catch (Exception error) { Report(error); }
        try { uiEnhancements.Update(); }
        catch (Exception error) { Report(error); }
        try { cameraZoom.Update(); }
        catch (Exception error) { Report(error); }
        try { secret.Update(); }
        catch (Exception error) { Report(error); }
        try { routines.Update(); }
        catch (Exception error) { Report(error); }
        fateSupport.Update(Environment.TickCount64);
        itemSubmit.Update(Environment.TickCount64);
        fateFarm.Update();
        try { tools.Update(); } catch (Exception e) { Report(e); }
        try
        {
            objectScale.Update(config.ObjectScale);
            if (objectScale.ConfirmedConflict && config.ObjectScale.Enabled)
            { config.ObjectScale.Enabled = false; MarkChanged(); }
        }
        catch (Exception error) { Report(error); }
        try
        {
            if (sourceCheckRequested || Stopwatch.GetElapsedTime(lastSourceCheck).TotalSeconds >= 1)
            {
                sourceCheckRequested = false;
                CheckSources();
            }
        }
        catch (Exception e) { lastSourceCheck = Stopwatch.GetTimestamp(); Report(e); }

        if (BeginModule(5))
        {
            try { statistics.UpdateFps(Active(5), config.Fps); execution.Clear(5); }
            catch (Exception error) { ModuleFailed(5, error); }
        }
        if (BeginModule(6)) try
        {
            bool pingActive = Active(6) && client.IsLoggedIn;
            var world = pingActive ? objects.LocalPlayer?.CurrentWorld : null;
            uint worldId = world?.RowId ?? 0;
            if (!pingWorld.TryGet(worldId, out uint dataCenterId))
            {
                dataCenterId = world?.ValueNullable?.DataCenter.RowId ?? 0u;
                pingWorld.Store(worldId, dataCenterId);
            }
            statistics.UpdatePing(pingActive, config.Ping, dataCenterId);
            var ping = statistics.Monitor.Current;
            execution.Clear(6);
            if (ReferenceEquals(lastPingStatus, ping)) return;
            settings.PingStatus = ping.State == PingMeasurementState.Disabled ? "Ping 功能目前已停用。" :
                string.IsNullOrEmpty(ping.Address) ? ping.Error ?? "正在取得測量位址…" :
                (ping.UsingDataCenter ? "使用資料中心備援位址（連線經過轉接時，可能與實際遊戲連線延遲不同）" :
                    "使用遊戲連線位址") + "\n" + ping.Address +
                (ping.Error is null ? "" : "\n" + ping.Error);
            lastPingStatus = ping;
        }
        catch (Exception error) { ModuleFailed(6, error); }
    }

    private void OnDrawHud(AddonEvent _, AddonArgs args)
    {
        try
        {
            var addon = (AtkUnitBase*)args.Addon.Address;
            var player = objects.LocalPlayer;
            bool combat = conditions[ConditionFlag.InCombat];
            bool pve = !client.IsPvP;
            if (args.AddonName is "_ParameterWidget" or "_ScreenText")
            {
                if (BeginModule(0)) try
                {
                    if (args.AddonName == (config.UseScreenText ? "_ScreenText" : "_ParameterWidget"))
                    {
                        bool show = Active(0) && player != null && !(config.UseScreenText && Cutscene());
                        bool viper = player?.ClassJob.RowId == TimerLogic.ViperJob && pve;
                        var remaining = show ? timer.Remaining(player!, viper) : null;
                        var hints = show && pve && config.NextCombo.Enabled
                            ? nextCombo.Update(player!) : nextCombo.Clear();
                        hud.Draw(addon, config, remaining,
                            show && config.AlwaysVisible, viper, player?.EntityId ?? 0, hints,
                            show && pve && !Cutscene() && settings.EditComboIcons,
                            show && pve && !Cutscene() && settings.EditComboCountdown);
                    }
                    else hud.Remove(addon);
                    execution.Clear(0);
                }
                catch (Exception error) { ModuleFailed(0, error); }
            }
            if (args.AddonName == "_EnemyList" && BeginModule(2))
            {
                try
                {
                    statuses.Update((AddonEnemyList*)addon, Active(2) && pve, player?.EntityId ?? 0, config.EnemyDebuffs);
                    execution.Clear(2);
                }
                catch (Exception error) { ModuleFailed(2, error); }
            }
            if ((args.AddonName is "_TargetInfo" or "_TargetInfoBuffDebuff") && BeginModule(4))
            {
                try
                {
                    personal.Update(addon, args.AddonName, Active(4) && pve,
                        targets.Target as Dalamud.Game.ClientState.Objects.Types.IBattleChara,
                        player?.EntityId ?? 0, config.PersonalDebuffs.Scale);
                    execution.Clear(4);
                }
                catch (Exception error) { ModuleFailed(4, error); }
            }
            if (DistanceDisplay.Hosts.Contains(args.AddonName) && BeginModule(3))
            {
                try
                {
                    distances.Update(addon, args.AddonName, Active(3) && pve && !Cutscene(), combat, config.Distance);
                    execution.Clear(3);
                }
                catch (Exception error) { ModuleFailed(3, error); }
            }
        }
        catch (Exception e) { Report(e); }
    }

    private void Draw()
    {
        try { settings.Draw(); tools.Overlay(); }
        catch (Exception e) { Report(e); }

        if (BeginModule(1)) try
        {
            if (Active(1) && conditions[ConditionFlag.InCombat] && !client.IsPvP)
                enemyHp.Draw(gui.GetAddonByName<AtkUnitBase>("_EnemyList"), config.EnemyHp);
            else enemyHp.Release();
            execution.Clear(1);
        }
        catch (Exception error) { ModuleFailed(1, error); }
        if (!Active(0) || objects.LocalPlayer is null)
            settings.EditComboIcons = settings.EditComboCountdown = false;
        if ((config.NextCombo.Enabled || config.ComboVisual.ProgressBarEnabled ||
            settings.EditComboIcons || settings.EditComboCountdown) && BeginModule(0)) try
        {
            var addon = gui.GetAddonByName<AtkUnitBase>(config.UseScreenText ? "_ScreenText" : "_ParameterWidget");
            bool show = Active(0) && objects.LocalPlayer != null && !(config.UseScreenText && Cutscene());
            bool editIcons = settings.EditComboIcons, editCountdown = settings.EditComboCountdown;
            hud.DrawNext(addon, config, show && !client.IsPvP, editIcons);
            hud.DrawProgress(addon, config, show);
            hud.DrawPlacementFrames(addon, config, show && !client.IsPvP && !Cutscene(),
                ref editIcons, ref editCountdown, placementChanged);
            settings.EditComboIcons = editIcons; settings.EditComboCountdown = editCountdown;
            execution.Clear(0);
        }
        catch (Exception error) { ModuleFailed(0, error); }
        if (BeginModule(6)) try
        {
            statistics.Draw(Active(6) && client.IsLoggedIn, Cutscene(), config.Ping);
            execution.Clear(6);
        }
        catch (Exception error) { ModuleFailed(6, error); }
        try
        {
            if (dirty && !ImGui.IsAnyItemActive() && Stopwatch.GetElapsedTime(lastSave).TotalMilliseconds > 500)
            {
                pi.SavePluginConfig(config);
                lastSave = Stopwatch.GetTimestamp(); dirty = false;
            }
        }
        catch (Exception e) { Report(e); }
    }

    private void CleanupModule(int module)
    {
        switch (module)
        {
            case 0:
                settings.EditComboIcons = settings.EditComboCountdown = false;
                hud.ClearProgress();
                hud.Remove(gui.GetAddonByName<AtkUnitBase>("_ParameterWidget"));
                hud.Remove(gui.GetAddonByName<AtkUnitBase>("_ScreenText"));
                break;
            case 1: enemyHp.Release(); break;
            case 2: statuses.Release(gui.GetAddonByName<AddonEnemyList>("_EnemyList")); break;
            case 3:
                foreach (var host in DistanceDisplay.Hosts)
                    distances.Release(gui.GetAddonByName<AtkUnitBase>(host));
                break;
            case 4:
                personal.Restore(gui.GetAddonByName<AtkUnitBase>("_TargetInfo"));
                personal.Restore(gui.GetAddonByName<AtkUnitBase>("_TargetInfoBuffDebuff"));
                break;
            case 5: statistics.UpdateFps(false, config.Fps); break;
            case 6: statistics.StopPing(); break;
        }
    }

    private bool Cutscene() => conditions[ConditionFlag.WatchingCutscene] ||
        conditions[ConditionFlag.WatchingCutscene78] || conditions[ConditionFlag.OccupiedInCutSceneEvent];

    private void OnFinalizeHud(AddonEvent _, AddonArgs args)
    {
        try { Cleanup((AtkUnitBase*)args.Addon.Address, args.AddonName); }
        catch (Exception e) { Report(e); }
    }

    private void Cleanup(AtkUnitBase* addon, string name)
    {
        if (addon == null) return;
        void Clean(int module, Action action)
        {
            try { action(); }
            catch (Exception error) { log.Warning(error, "Could not restore {Module} during HUD finalization.", SettingsUi.Names[module]); }
        }
        if (name is "_ParameterWidget" or "_ScreenText") Clean(0, () => hud.Remove(addon));
        if (name == "_EnemyList")
        {
            Clean(2, () => statuses.Release((AddonEnemyList*)addon));
            enemyHp.Release();
        }
        if (name is "_TargetInfo" or "_TargetInfoBuffDebuff") Clean(4, () => personal.Restore(addon));
        if (DistanceDisplay.Hosts.Contains(name)) Clean(3, () => distances.Release(addon));
    }

    private void Report(Exception error)
    {
        if (Stopwatch.GetElapsedTime(lastError).TotalSeconds < 10) return;
        lastError = Stopwatch.GetTimestamp();
        log.Error(error, "Nexus HUD display update failed.");
    }

    public void Dispose()
    {
        commands.RemoveHandler("/ct");
        if (speedCommandRegistered) commands.RemoveHandler("/ctspeed");
        if (fateCommandRegistered) commands.RemoveHandler("/ctfate");
        pi.UiBuilder.OpenConfigUi -= OpenSettings;
        pi.UiBuilder.OpenMainUi -= OpenSettings;
        pi.UiBuilder.Draw -= Draw;
        framework.Update -= OnFramework;
        pi.ActivePluginsChanged -= OnActivePluginsChanged;
        lifecycle.UnregisterListener(AddonEvent.PreDraw, OnDrawHud);
        lifecycle.UnregisterListener(AddonEvent.PreDraw, tools.BeforeEntryDraw);
        lifecycle.UnregisterListener(AddonEvent.PreRequestedUpdate, tools.BeforeShop);
        lifecycle.UnregisterListener(AddonEvent.PostRequestedUpdate, tools.AfterShop);
        lifecycle.UnregisterListener(AddonEvent.PreFinalize, OnFinalizeHud);
        lifecycle.UnregisterListener(AddonEvent.PostSetup, itemSubmit.OnRequestOpened);
        try
        {
            framework.RunOnFrameworkThread(() =>
            {
                for (int module = 0; module < 7; module++)
                {
                    try { CleanupModule(module); }
                    catch (Exception e) { log.Warning(e, "Could not fully clean up {Module}.", SettingsUi.Names[module]); }
                }
                try { objectScale.Dispose(); }
                catch (Exception e) { log.Warning(e, "Could not fully clean up Object Scale."); }
                try { movementSpeed.Dispose(); }
                catch (Exception e) { log.Warning(e, "Could not fully clean up Movement Speed."); }
                try { uiEnhancements.Dispose(); }
                catch (Exception e) { log.Warning(e, "Could not fully clean up UI enhancements."); }
                try { cameraZoom.Dispose(); }
                catch (Exception e) { log.Warning(e, "Could not fully restore Camera Zoom."); }
                try { secret.Dispose(); }
                catch (Exception e) { log.Warning(e, "Could not fully clean up Secret modules."); }
                try { routines.Dispose(); }
                catch (Exception e) { log.Warning(e, "Could not fully clean up routine tools."); }
                try { tools.Dispose(); } catch (Exception e) { log.Warning(e, "Nexus tools cleanup failed."); }
                fateFarm.Dispose();
                fateSupport.Dispose();
                statistics.Dispose();
            }).GetAwaiter().GetResult();
        }
        finally
        {
            settings.Dispose();
            if (dirty) pi.SavePluginConfig(config);
        }
    }
}
