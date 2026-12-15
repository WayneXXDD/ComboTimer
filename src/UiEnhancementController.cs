using System.Diagnostics;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class UiEnhancementController : IDisposable
{
    private const string DyeAddon = "ColorantColoring";
    private static readonly string[] SourceModules = ["LargerColorantColoringPreviewComponent", "LargerIME"];
    private readonly IDalamudPluginInterface pi;
    private readonly IAddonLifecycle lifecycle;
    private readonly IGameGui gui;
    private readonly IPluginLog log;
    private readonly DyePreviewSettings dye;
    private readonly ImeSettings ime;
    private readonly Action changed;
    private readonly Func<string, bool?> query;
    private readonly DrModuleState[] source = [DrModuleState.Unknown, DrModuleState.Unknown];
    private readonly string?[] faults = new string?[2];
    private readonly List<UiNodeLease> dyeLeases = [];
    private UiNodeLease? imeLease;
    private nint dyeAddress, imeAddress;
    private ushort imeAddonId;
    private long lastSources, lastTick;
    private volatile bool sourceRequested = true;
    private bool subscribed, disposed, dyeApplied;
    private int pendingDisable;

    internal UiEnhancementController(IDalamudPluginInterface pi, IAddonLifecycle lifecycle,
        IGameGui gui, IPluginLog log, DyePreviewSettings dye, ImeSettings ime, Action changed)
    {
        this.pi = pi; this.lifecycle = lifecycle; this.gui = gui; this.log = log;
        this.dye = dye; this.ime = ime; this.changed = changed;
        var subscriber = pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
        query = name => subscriber.InvokeFunc(name);
    }

    internal bool Enabled(int feature) => feature == 0 ? dye.Enabled : ime.Enabled;
    internal string? BlockReason(int feature) => source[feature] switch
    {
        DrModuleState.Active => "DR / FDR 的同名模組已啟用，Nexus 對應功能已自動關閉。",
        DrModuleState.Unknown => "無法確認 DR / FDR 的同名模組狀態，Nexus 暫停此功能。",
        DrModuleState.Ambiguous => "同時載入多個 DR / FDR，Nexus 暫停此功能以避免衝突。",
        _ => null,
    };
    internal string Status(int feature) => faults[feature] ?? BlockReason(feature) ??
        (!Enabled(feature) ? "此功能已關閉。" : feature == 0
            ? dyeApplied ? "已放大目前的染色預覽。" : "已啟用，開啟染色視窗時生效。"
            : imeLease is null ? "已啟用，等待遊戲輸入框取得焦點。" : "已套用目前的輸入法倍率。");
    internal bool Faulted(int feature) => faults[feature] is not null;

    internal void SetEnabled(int feature, bool value)
    {
        if (disposed || value && BlockReason(feature) is not null) return;
        if (feature == 0) dye.Enabled = value; else ime.Enabled = value;
        faults[feature] = null;
        if (!value) System.Threading.Interlocked.Or(ref pendingDisable, 1 << feature);
        sourceRequested = true;
        changed();
    }

    private void OnPluginsChanged(IActivePluginsChangedEventArgs _) => sourceRequested = true;

    private void RefreshSources()
    {
        if (!sourceRequested && lastSources != 0 && Stopwatch.GetElapsedTime(lastSources).TotalMilliseconds < 500) return;
        sourceRequested = false; lastSources = Stopwatch.GetTimestamp();
        int count = pi.InstalledPlugins.Count(p => p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        for (int i = 0; i < source.Length; i++)
        {
            bool? active = null; bool success = false;
            if (count == 1) try { active = DrLookup.Query(SourceModules[i], query); success = true; } catch { }
            source[i] = DrModuleRules.Resolve(count, active, success);
            if (source[i] == DrModuleState.Active && Enabled(i))
            {
                if (i == 0) dye.Enabled = false; else ime.Enabled = false;
                changed();
            }
        }
    }

    internal void Update()
    {
        if (disposed) return;
        if (!subscribed)
        {
            // Both callbacks execute while the affected addon is still live.
            lifecycle.RegisterListener(AddonEvent.PreFinalize, OnLifecycle);
            lifecycle.RegisterListener(AddonEvent.PreSetup, OnLifecycle);
            pi.ActivePluginsChanged += OnPluginsChanged;
            subscribed = true;
        }
        RefreshSources();
        int disabled = System.Threading.Interlocked.Exchange(ref pendingDisable, 0);
        for (int i = 0; i < 2; i++)
            if ((disabled & (1 << i)) != 0 || !Enabled(i) || source[i] != DrModuleState.Clear)
            {
                // If the source module is already active, hand off instead of undoing its geometry.
                if (source[i] == DrModuleState.Active) Forget(i);
                else TryRestore(i);
            }
        if (lastTick != 0 && Stopwatch.GetElapsedTime(lastTick).TotalMilliseconds < 100) return;
        lastTick = Stopwatch.GetTimestamp();
        if (dye.Enabled && source[0] == DrModuleState.Clear && faults[0] is null)
            Run(0, ApplyDye);
        if (ime.Enabled && source[1] == DrModuleState.Clear && faults[1] is null)
            Run(1, ApplyIme);
    }

    private void Run(int feature, Action action)
    {
        try { action(); }
        catch (Exception error)
        {
            faults[feature] = "此功能已暫停，詳細原因已寫入紀錄。可按重試並啟用。";
            if (feature == 0) dye.Enabled = false; else ime.Enabled = false;
            changed();
            TryRestore(feature);
            log.Error(error, "{Module} stopped; other Nexus features remain available.", SourceModules[feature]);
        }
    }

    private static AtkUnitBase* FindAddon(ushort id)
    {
        var stage = AtkStage.Instance();
        return stage == null || stage->RaptureAtkUnitManager == null ? null :
            stage->RaptureAtkUnitManager->AtkUnitManager.GetAddonById(id);
    }

    private void ApplyDye()
    {
        var addon = gui.GetAddonByName<AtkUnitBase>(DyeAddon);
        if (addon == null || !addon->IsReady || addon->RootNode == null) return;
        if (dyeApplied)
        {
            if ((nint)addon == dyeAddress && dyeLeases.Count != 0 &&
                dyeLeases[0].IsLive(addon)) return;
            Forget(0);
        }
        var window = addon->WindowNode;
        var preview = addon->GetComponentNodeById(71);
        // Fail closed for a changed layout rather than applying half of the expected geometry.
        if (window == null || window->Component == null || preview == null || preview->Component == null ||
            addon->GetNodeById(70) == null || addon->GetNodeById(17) == null) return;
        dyeAddress = (nint)addon;
        Change(addon, (AtkResNode*)window, new(Width: 754), dyeLeases);
        var manager = &window->Component->UldManager;
        if (manager->NodeList != null && manager->NodeListCount <= 4096)
            for (int i = 0; i < manager->NodeListCount; i++)
            {
                var node = manager->NodeList[i];
                if (node == null || node == (AtkResNode*)window) continue;
                var width = DyePreviewLayout.WindowWidth(node->Width);
                float? x = node->X == 621 ? 721 : null;
                if (width.HasValue || x.HasValue) Change(addon, node, new(Width: width, X: x), dyeLeases);
            }
        foreach (uint id in new uint[] { 70, 71, 17, 72, 73, 74, 75, 76, 77, 78, 79, 80 })
            if (DyePreviewLayout.AddonNode(id) is { } patch)
                Change(addon, addon->GetNodeById(id), patch, dyeLeases);
        foreach (uint id in new uint[] { 3, 4, 5 })
            if (DyePreviewLayout.PreviewNode(id) is { } patch)
                Change(addon, preview->Component->UldManager.SearchNodeById(id), patch, dyeLeases);
        dyeApplied = dyeLeases.Count != 0;
    }

    private static void Change(AtkUnitBase* addon, AtkResNode* node, UiPatch patch, List<UiNodeLease> leases)
    {
        if (node == null || leases.Any(l => l.Address == (nint)node)) return;
        var route = UiNodeRoute.Capture(addon, node);
        if (route is null) throw new InvalidOperationException("The expected dye node is not in the live addon tree.");
        var lease = new UiNodeLease(route, UiNodeLease.Read(node));
        leases.Add(lease); // Keep restoration reachable even if a native setter fails.
        if (!lease.Apply(addon, patch)) throw new InvalidOperationException("Dye preview changed during setup.");
    }

    private void ApplyIme()
    {
        var stage = AtkStage.Instance();
        if (stage == null || stage->AtkInputManager == null || stage->RaptureAtkUnitManager == null) { TryRestore(1); return; }
        var manager = stage->AtkInputManager;
        if (!manager->IsTextInputActive || manager->TextInput == null ||
            manager->TextInput->TargetTextInputEventInterface == null) { TryRestore(1); return; }
        var node = manager->TextInput->TargetTextInputEventInterface->GetOwnerNode();
        if (node == null) { TryRestore(1); return; }
        var addon = stage->RaptureAtkUnitManager->AtkUnitManager.GetAddonByNode(node);
        if (addon == null || !addon->IsReady || addon->RootNode == null) { TryRestore(1); return; }
        var component = node->GetAsAtkComponentTextInput();
        if (component == null) { TryRestore(1); return; }
        var background = component->AtkComponentInputBase.AtkComponentBase.UldManager.SearchNodeById(4);
        if (background == null) { TryRestore(1); return; }
        if ((nint)addon != imeAddress || addon->Id != imeAddonId || imeLease?.Address != (nint)background)
        {
            TryRestore(1);
            var route = UiNodeRoute.Capture(addon, background);
            if (route is null) return;
            imeLease = new(route, UiNodeLease.Read(background));
            imeAddress = (nint)addon; imeAddonId = addon->Id;
        }
        if (imeLease is not null && !imeLease.Apply(addon, new(ScaleX: ime.Scale, ScaleY: ime.Scale)))
            Forget(1);
    }

    private void OnLifecycle(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        if (addon == null) return;
        try
        {
        if ((nint)addon == dyeAddress)
        {
            if (type == AddonEvent.PreFinalize) RestoreDye(addon);
            else Forget(0);
        }
        if ((nint)addon == imeAddress)
        {
            if (type == AddonEvent.PreFinalize) RestoreIme(addon);
            else Forget(1);
        }
        }
        catch (Exception error)
        {
            if ((nint)addon == dyeAddress) Forget(0);
            if ((nint)addon == imeAddress) Forget(1);
            log.Warning(error, "UI restoration could not complete before addon finalization.");
        }
    }

    private void TryRestore(int feature)
    {
        try
        {
            if (feature == 0)
            {
                if (dyeAddress == 0) return;
                RestoreDye(gui.GetAddonByName<AtkUnitBase>(DyeAddon));
            }
            else
            {
                if (imeLease is null) return;
                RestoreIme(FindAddon(imeAddonId));
            }
        }
        catch (Exception error)
        {
            Forget(feature);
            log.Warning(error, "Could not fully restore {Module}.", SourceModules[feature]);
        }
    }

    private void RestoreDye(AtkUnitBase* addon)
    {
        foreach (var lease in dyeLeases) lease.Restore(addon);
        Forget(0);
    }
    private void RestoreIme(AtkUnitBase* addon) { imeLease?.Restore(addon); Forget(1); }
    private void Forget(int feature)
    {
        if (feature == 0) { dyeLeases.Clear(); dyeAddress = 0; dyeApplied = false; }
        else { imeLease = null; imeAddress = 0; imeAddonId = 0; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (subscribed)
        {
            lifecycle.UnregisterListener(OnLifecycle);
            pi.ActivePluginsChanged -= OnPluginsChanged;
        }
        TryRestore(0); TryRestore(1);
    }
}
