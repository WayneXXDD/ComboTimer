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
// Gameplay Scale, Height, HitboxRadius, model data and camera offsets are never written.
internal sealed unsafe class ObjectScaleController(
    IDalamudPluginInterface pi, IObjectTable objects, ITargetManager targets, IFramework framework,
    IClientState client, ICondition conditions, IGameInteropProvider interop, IPluginLog log) : IDisposable
{
    private sealed class Entry(int index, ulong id, uint entityId, nint draw, int model, int skeleton, CompiledScaleRule rule)
    {
        internal readonly int Index = index;
        internal readonly ulong Id = id;
        internal readonly uint EntityId = entityId;
        internal readonly nint Draw = draw;
        internal readonly int Model = model, Skeleton = skeleton;
        internal readonly CompiledScaleRule Rule = rule;
        internal readonly RenderScaleLease Lease = new();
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
    private long lastScan, lastConflict, retryAfter, lastPreview;
    private int previewRequested;
    private ScaleTarget? preview;
    private bool conflict, faultPending;
    private string? conflictText, failureText;
    internal bool Blocked => conflict;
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
        try { UpdateCore(settings); }
        catch (Exception error)
        {
            Fault(error);
            try { Stop(); }
            catch (Exception cleanup) { log.Warning(cleanup, "Object Scale cleanup failed."); }
            faultPending = false;
        }
    }

    private void UpdateCore(ObjectScaleSettings settings)
    {
        if (Volatile.Read(ref previewRequested) != 0 &&
            (lastPreview == 0 || Stopwatch.GetElapsedTime(lastPreview).TotalMilliseconds >= 250))
        {
            Interlocked.Exchange(ref previewRequested, 0);
            RefreshPreview(); lastPreview = Stopwatch.GetTimestamp();
        }
        if (lastConflict == 0 || Stopwatch.GetElapsedTime(lastConflict).TotalMilliseconds >= 500)
        {
            lastConflict = Stopwatch.GetTimestamp();
            conflictText = null; conflict = false;
            if (pi.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName == "DailyRoutines"))
            {
                try
                {
                    var ipc = pi.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled");
                    bool? newer = ipc.InvokeFunc("CustomizeGameObjectScale");
                    bool? older = ipc.InvokeFunc("CustomizeGameObject");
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
        if (faultPending)
        {
            faultPending = false; Stop();
            retryAfter = Stopwatch.GetTimestamp();
        }
        bool suspended = !settings.Enabled || conflict || !client.IsLoggedIn || client.IsPvP ||
            objects.LocalPlayer is null || conditions[ConditionFlag.BetweenAreas] ||
            conditions[ConditionFlag.BetweenAreas51] || conditions[ConditionFlag.WatchingCutscene] ||
            conditions[ConditionFlag.WatchingCutscene78] || conditions[ConditionFlag.OccupiedInCutSceneEvent];
        if (suspended) { Stop(); return; }
        if (failureText is not null && Stopwatch.GetElapsedTime(retryAfter).TotalSeconds < 10) return;
        try
        {
            if (revision != settings.Revision)
            {
                ReleaseEntries(false);
                rules = settings.Snapshot;
                revision = settings.Revision;
                if (rules.Length == 0)
                { Stop(); revision = settings.Revision; failureText = null; return; }
                if (nameplateHook is null)
                {
                    nameplateHook = interop.HookFromAddress<NativeObject.Delegates.GetNamePlateWorldPosition>(
                        (nint)NativeObject.MemberFunctionPointers.GetNamePlateWorldPosition, Nameplate);
                    nameplateHook.Enable();
                }
                lastScan = 0;
            }
            if (rules.Length == 0) return;
            if (lastScan == 0 || Stopwatch.GetElapsedTime(lastScan).TotalMilliseconds >= 250)
            { Scan(); lastScan = Stopwatch.GetTimestamp(); }
            failureText = null;
        }
        catch (Exception error) { Fault(error); Stop(); faultPending = false; }
    }

    private bool Live(nint address, Entry e, out NativeObject* p)
    {
        p = null;
        if (e.Index < 0 || e.Index >= objects.Length || objects.GetObjectAddress(e.Index) != address) return false;
        var candidate = (NativeObject*)address;
        if ((ulong)candidate->GetGameObjectId() != e.Id || candidate->EntityId != e.EntityId ||
            (nint)candidate->DrawObject != e.Draw) return false;
        var character = (Character*)candidate;
        if (character->ModelContainer.ModelCharaId != e.Model || character->ModelContainer.ModelSkeletonId != e.Skeleton) return false;
        p = candidate; return true;
    }

    private void Scan()
    {
        foreach (var pair in entries.ToArray())
            if (!Live(pair.Key, pair.Value, out _)) entries.Remove(pair.Key);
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
            var address = (nint)go->VirtualTable->Update;
            if (!updateHooks.ContainsKey(address))
            {
                if (updateHooks.Count >= 32) throw new InvalidOperationException("Too many distinct character update functions.");
                Hook<NativeObject.Delegates.Update>? hook = null;
                hook = interop.HookFromAddress<NativeObject.Delegates.Update>(address, native =>
                {
                    Entry? e = framework.IsInFrameworkUpdateThread && entries.TryGetValue((nint)native, out var found) ? found : null;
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
                        if (root && finished && completed && !faultPending)
                            try { After((nint)native); } catch (Exception ex) { Fault(ex); }
                    }
                });
                updateHooks.Add(address, hook);
                hook.Enable();
            }
            entries[obj.Address] = new(go->ObjectIndex, obj.GameObjectId, go->EntityId,
                (nint)go->DrawObject, subject.ModelCharaId, subject.ModelSkeletonId, rule);
        }
    }

    private void Before(nint address, bool flush = false)
    {
        if (!entries.TryGetValue(address, out var e) || !Live(address, e, out var p)) return;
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
        if (!entries.TryGetValue(address, out var e) || !Live(address, e, out var p)) return;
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

    private NativeVector3* Nameplate(NativeObject* obj, NativeVector3* output)
    {
        var result = nameplateHook!.Original(obj, output);
        if (result == null || !framework.IsInFrameworkUpdateThread || faultPending) return result;
        try
        {
            if (entries.TryGetValue((nint)obj, out var e) && e.HasNameplateHeight && !e.Lease.Updating && Live((nint)obj, e, out _))
                result->Y = ObjectScaleMath.NameplateY(obj->Position.Y,
                    obj->Position.Y + e.NativeNameplateHeight, e.Rule);
        }
        catch (Exception ex) { Fault(ex); }
        return result;
    }

    private void Fault(Exception error)
    {
        if (faultPending) return;
        faultPending = true;
        failureText = "Object Scale 發生錯誤，已暫停並會重試；其他功能不受影響。";
        retryAfter = Stopwatch.GetTimestamp();
        log.Error(error, "Object Scale suspended.");
    }

    private void ReleaseEntries(bool flush = true)
    {
        foreach (var address in entries.Keys)
            try { Before(address, flush); }
            catch (Exception error) { log.Warning(error, "Could not restore a scaled render object."); }
        entries.Clear();
    }

    private void Stop()
    {
        ReleaseEntries();
        foreach (var hook in updateHooks.Values) hook.Dispose();
        updateHooks.Clear();
        nameplateHook?.Dispose(); nameplateHook = null;
        revision = -1;
    }

    public void Dispose() => Stop();
}
