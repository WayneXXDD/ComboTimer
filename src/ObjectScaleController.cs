using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using NativeVector3 = FFXIVClientStructs.FFXIV.Common.Math.Vector3;

namespace WayneComboTimer;

// Rule discovery is throttled; active render objects are updated after their own native update.
// Visual mode changes render objects. Optional legacy mode changes logical scale and redraws.
// Neither mode provides radius customization; legacy mode preserves the original hitbox radius.
internal sealed unsafe class ObjectScaleController(
    IDalamudPluginInterface pi, IObjectTable objects, ITargetManager targets, IFramework framework,
    IClientState client, ICondition conditions, IGameInteropProvider interop, IPluginLog log,
    Action<string> notify) : IDisposable
{
    private sealed class Entry(int index, ulong id, uint entityId, nint draw, int model, int skeleton, CompiledScaleRule rule, bool legacy)
    {
        internal readonly int Index = index;
        internal readonly ulong Id = id;
        internal readonly uint EntityId = entityId;
        internal readonly nint Draw = draw;
        internal readonly int Model = model, Skeleton = skeleton;
        internal readonly CompiledScaleRule Rule = rule;
        internal readonly RenderScaleLease Lease = new();
        internal readonly bool Legacy = legacy;
        internal readonly LegacyDrScaleLease LegacyLease = new();
        internal long LastRedraw;
        internal bool RedrawPending;
        internal float NativeNameplateHeight;
        internal bool HasNameplateHeight;
        internal float NaturalVfx, AppliedVfx;
        internal bool OwnsVfx;
    }

    private readonly Dictionary<nint, Entry> entries = [];
    private readonly Dictionary<nint, Hook<NativeObject.Delegates.Update>> updateHooks = [];
    private Hook<NativeObject.Delegates.GetNamePlateWorldPosition>? nameplateHook;
    private CompiledScaleRule[] rules = [];
    private int revision = -1;
    private long lastScan, lastConflict, lastPreview;
    private int previewRequested;
    private ScaleTarget? preview;
    private bool conflict, faultPending, legacyMode, disposed;
    private volatile bool active;
    private string? conflictText, failureText;
    internal bool Blocked => conflict;
    internal bool ConfirmedConflict { get; private set; }
    internal string? Status => conflictText ?? failureText;
    internal int ActiveCount => entries.Count;

    internal ScaleTarget? Target()
    {
        Interlocked.Exchange(ref previewRequested, 1);
        return Volatile.Read(ref preview);
    }

    private void RefreshPreview()
    {
        ScaleTarget? snapshot = null;
        if (targets.Target is ICharacter target && target.Address != 0)
        {
            var p = (Character*)target.Address;
            snapshot = new(new(target.Name.TextValue, target.BaseId, target.GameObjectId,
                p->ModelContainer.ModelCharaId, p->ModelContainer.ModelSkeletonId));
        }
        Volatile.Write(ref preview, snapshot);
    }

    internal void Update(ObjectScaleSettings settings)
    {
        if (disposed) return;
        try { UpdateCore(settings); }
        catch (Exception error) { Fault(error); }
        // Detours only flag failures. Restore and disable outside the native callback.
        if (faultPending)
        {
            Suspend();
            faultPending = false;
            try { notify(failureText!); }
            catch (Exception error) { log.Warning(error, "Object Scale notification failed."); }
        }
    }

    private void UpdateCore(ObjectScaleSettings settings)
    {
        if (faultPending) return;
        if (Volatile.Read(ref previewRequested) != 0 &&
            (lastPreview == 0 || Stopwatch.GetElapsedTime(lastPreview).TotalMilliseconds >= 250))
        {
            Interlocked.Exchange(ref previewRequested, 0);
            RefreshPreview(); lastPreview = Stopwatch.GetTimestamp();
        }
        if (lastConflict == 0 || Stopwatch.GetElapsedTime(lastConflict).TotalMilliseconds >= 500)
        {
            lastConflict = Stopwatch.GetTimestamp();
            conflictText = null; conflict = false; ConfirmedConflict = false;
            if (pi.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName == "DailyRoutines"))
            {
                try
                {
                    var ipc = pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
                    bool? newer = DrLookup.Query("CustomizeGameObjectScale", key => ipc.InvokeFunc(key));
                    bool? older = DrLookup.Current ? null : ipc.InvokeFunc("CustomizeGameObject");
                    ConfirmedConflict = newer == true || older == true;
                    conflict = newer == true || older == true || (newer is null && older is null);
                    if (conflict) conflictText = newer == true || older == true
                        ? "DR 的對象縮放已啟用，Object Scale 已自動關閉。停用 DR 的縮放模組後，可重新勾選；其他 DR 功能不受影響。"
                        : "目前無法確認 DR 縮放模組的開關，Object Scale 暫不啟用。";
                }
                catch
                {
                    conflict = true;
                    conflictText = "無法取得 DR 縮放模組狀態，Object Scale 暫不啟用。";
                }
            }
        }
        if (!settings.Enabled)
        {
            Suspend();
            failureText = null;
            return;
        }
        // A new zone, a rule edit or a timer must never retry a failed hook.
        if (failureText is not null) return;
        bool suspended = conflict || !client.IsLoggedIn || client.IsPvP ||
            objects.LocalPlayer is null || conditions[ConditionFlag.BetweenAreas] ||
            conditions[ConditionFlag.BetweenAreas51] || conditions[ConditionFlag.WatchingCutscene] ||
            conditions[ConditionFlag.WatchingCutscene78] || conditions[ConditionFlag.OccupiedInCutSceneEvent];
        if (suspended) { Suspend(); return; }
        if (revision != settings.Revision)
        {
            ReleaseEntries(false);
            rules = settings.Snapshot;
            legacyMode = settings.LegacyDrMode;
            revision = settings.Revision;
            if (rules.Length == 0) { Suspend(); revision = settings.Revision; return; }
            lastScan = 0;
        }
        if (rules.Length == 0) return;
        if (lastScan == 0 || Stopwatch.GetElapsedTime(lastScan).TotalMilliseconds >= 250)
        { Scan(); lastScan = Stopwatch.GetTimestamp(); }
    }

    // A redraw may replace DrawObject without replacing the game object.
    private bool ActorLive(nint address, Entry e, out NativeObject* p)
    {
        p = null;
        if (e.Index < 0 || e.Index >= objects.Length || objects.GetObjectAddress(e.Index) != address) return false;
        var candidate = (NativeObject*)address;
        if ((ulong)candidate->GetGameObjectId() != e.Id || candidate->EntityId != e.EntityId) return false;
        p = candidate; return true;
    }

    private static bool SameModel(NativeObject* p, Entry e)
    {
        var character = (Character*)p;
        return character->ModelContainer.ModelCharaId == e.Model && character->ModelContainer.ModelSkeletonId == e.Skeleton;
    }

    private bool Live(nint address, Entry e, out NativeObject* p)
        => ActorLive(address, e, out p) && SameModel(p, e) &&
            (e.Legacy || ((nint)p->DrawObject == e.Draw && p->DrawObject != null));

    private void Scan()
    {
        foreach (var pair in entries.ToArray())
            if (!Live(pair.Key, pair.Value, out _))
            {
                RestoreLegacy(pair.Key, pair.Value);
                entries.Remove(pair.Key);
            }
        foreach (var obj in objects)
        {
            if (obj is not ICharacter || obj.Address == 0 || entries.ContainsKey(obj.Address)) continue;
            var p = (Character*)obj.Address;
            var go = &p->GameObject;
            if (go->DrawObject == null || !go->IsReadyToDraw()) continue;
            var subject = new ScaleSubject(rules.Any(r => r.Match == ObjectScaleMatch.Name) ? obj.Name.TextValue : "",
                obj.BaseId, obj.GameObjectId, p->ModelContainer.ModelCharaId, p->ModelContainer.ModelSkeletonId);
            var rule = rules.FirstOrDefault(r => r.Matches(subject));
            if (rule is null) continue;
            if (go->VirtualTable == null || (nint)go->VirtualTable->Update == 0) continue;
            // Create hooks only on a match. Cache function handles, never actors, across zones.
            if (!active)
            {
                nameplateHook ??= interop.HookFromAddress<NativeObject.Delegates.GetNamePlateWorldPosition>(
                    (nint)NativeObject.MemberFunctionPointers.GetNamePlateWorldPosition, Nameplate);
                nameplateHook.Enable();
                active = true;
            }
            var address = (nint)go->VirtualTable->Update;
            if (!updateHooks.TryGetValue(address, out var update))
            {
                if (updateHooks.Count >= 32) throw new InvalidOperationException("Too many distinct character update functions.");
                Hook<NativeObject.Delegates.Update>? hook = null;
                hook = interop.HookFromAddress<NativeObject.Delegates.Update>(address, native =>
                {
                    Entry? e = active && !faultPending && framework.IsInFrameworkUpdateThread &&
                        entries.TryGetValue((nint)native, out var found) ? found : null;
                    bool root = e?.Lease.BeginUpdate() ?? false;
                    bool completed = false;
                    try
                    {
                        if (root) try { Before((nint)native); } catch (Exception ex) { Fault(ex); }
                        hook!.Original(native);
                        completed = true;
                    }
                    finally
                    {
                        bool finished = e?.Lease.EndUpdate() ?? false;
                        if (root && finished && completed && active && !faultPending)
                            try { After((nint)native); } catch (Exception ex) { Fault(ex); }
                    }
                });
                updateHooks.Add(address, hook);
                update = hook;
            }
            if (!update.IsEnabled) update.Enable();
            entries[obj.Address] = new(go->ObjectIndex, obj.GameObjectId, go->EntityId,
                (nint)go->DrawObject, subject.ModelCharaId, subject.ModelSkeletonId, rule, legacyMode);
        }
    }

    private void Before(nint address, bool flush = false)
    {
        if (!entries.TryGetValue(address, out var e)) return;
        if (e.Legacy)
        {
            if (flush) RestoreLegacy(address, e);
            return;
        }
        if (!Live(address, e, out var p)) return;
        if (e.Lease.Restore((Vector3)p->DrawObject->Scale, out var natural))
        {
            p->DrawObject->Scale = (NativeVector3)natural;
            if (flush) p->DrawObject->NotifyTransformChanged();
            else p->DrawObject->IsTransformChanged = true;
        }
        if (e.OwnsVfx && MathF.Abs(p->VfxScale - e.AppliedVfx) < .0001f) p->VfxScale = e.NaturalVfx;
        e.OwnsVfx = false;
    }

    private void After(nint address)
    {
        if (!entries.TryGetValue(address, out var e)) return;
        if (!Live(address, e, out var p))
        {
            RestoreLegacy(address, e);
            entries.Remove(address);
            return;
        }
        if (e.Legacy) { ApplyLegacy(p, e); return; }
        var natural = (Vector3)p->DrawObject->Scale;
        if (!ObjectScaleMath.Finite(natural)) return;
        NativeVector3 anchor = default;
        nameplateHook!.Original(p, &anchor);
        e.NativeNameplateHeight = anchor.Y - p->Position.Y;
        e.HasNameplateHeight = float.IsFinite(e.NativeNameplateHeight);
        p->DrawObject->Scale = (NativeVector3)e.Lease.Apply(natural, e.Rule.Scale);
        p->DrawObject->NotifyTransformChanged();
        if (e.Rule.ScaleVfx)
        {
            e.NaturalVfx = p->VfxScale;
            e.AppliedVfx = e.NaturalVfx * e.Rule.Scale;
            if (float.IsFinite(e.AppliedVfx))
            { p->VfxScale = e.AppliedVfx; e.OwnsVfx = true; }
        }
    }

    private static LegacyScaleValues ReadLegacy(NativeObject* p)
        => new(p->Scale, ((Character*)p)->CharacterData.ModelScale, p->VfxScale, p->HitboxRadius);

    private static void WriteLegacy(NativeObject* p, LegacyScaleValues values)
    {
        p->Scale = values.Scale;
        ((Character*)p)->CharacterData.ModelScale = values.ModelScale;
        p->VfxScale = values.VfxScale;
        p->HitboxRadius = values.Radius;
    }

    private static void Redraw(NativeObject* p)
    {
        if (!p->IsReadyToDraw()) return;
        p->DisableDraw();
        p->EnableDraw();
    }

    private static void ApplyLegacy(NativeObject* p, Entry e)
    {
        var change = e.LegacyLease.Apply(ReadLegacy(p), e.Rule);
        WriteLegacy(p, change.Values);
        e.RedrawPending |= change.RebuildModel;
        if (e.RedrawPending && p->IsReadyToDraw() &&
            (e.LastRedraw == 0 || Stopwatch.GetElapsedTime(e.LastRedraw).TotalMilliseconds >= 250))
        {
            // Let the native redraw recompute derived height. Do not independently adjust nameplate Y.
            e.RedrawPending = false;
            e.LastRedraw = Stopwatch.GetTimestamp();
            Redraw(p);
            p->HitboxRadius = e.LegacyLease.Radius;
        }
    }

    private void RestoreLegacy(nint address, Entry e)
    {
        if (!e.Legacy || !ActorLive(address, e, out var p)) return;
        bool sameModel = SameModel(p, e);
        var change = e.LegacyLease.Restore(ReadLegacy(p), sameModel);
        WriteLegacy(p, change.Values);
        if (change.RebuildModel) Redraw(p);
        if (sameModel) p->HitboxRadius = change.Values.Radius;
    }

    private NativeVector3* Nameplate(NativeObject* obj, NativeVector3* output)
    {
        var result = nameplateHook!.Original(obj, output);
        if (result == null || !active || !framework.IsInFrameworkUpdateThread || faultPending) return result;
        try
        {
            if (entries.TryGetValue((nint)obj, out var e) && !e.Legacy && e.HasNameplateHeight && !e.Lease.Updating && Live((nint)obj, e, out _))
                result->Y = ObjectScaleMath.NameplateY(obj->Position.Y,
                    obj->Position.Y + e.NativeNameplateHeight, e.Rule);
        }
        catch (Exception ex) { Fault(ex); }
        return result;
    }

    private void Fault(Exception error)
    {
        if (failureText is not null) return;
        faultPending = true;
        failureText = "Object Scale 已暫停。請在 /ct 關閉再開啟此功能以重試。";
        log.Error(error, "Object Scale suspended.");
    }

    private void ReleaseEntries(bool flush = true)
    {
        foreach (var address in entries.Keys)
            try
            {
                var e = entries[address];
                if (e.Legacy) RestoreLegacy(address, e);
                else Before(address, flush);
            }
            catch (Exception error) { log.Warning(error, "Could not restore a scaled render object."); }
        entries.Clear();
    }

    private void Disable<T>(Hook<T> hook) where T : Delegate
    {
        try { if (hook.IsEnabled) hook.Disable(); }
        catch (Exception error) { log.Warning(error, "Object Scale hook disable failed."); }
    }

    private void Suspend()
    {
        if (revision == -1 && !active && entries.Count == 0) return;
        active = false;
        ReleaseEntries();
        foreach (var hook in updateHooks.Values) Disable(hook);
        if (nameplateHook is not null) Disable(nameplateHook);
        rules = [];
        Volatile.Write(ref preview, null);
        lastScan = 0;
        revision = -1;
    }

    private void Free(IDisposable hook)
    {
        try { hook.Dispose(); }
        catch (Exception error) { log.Warning(error, "Object Scale hook disposal failed."); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Suspend();
        foreach (var hook in updateHooks.Values) Free(hook);
        updateHooks.Clear();
        if (nameplateHook is not null) Free(nameplateHook);
    }
}
