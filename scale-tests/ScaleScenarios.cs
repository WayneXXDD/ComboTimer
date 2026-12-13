using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using GO = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using Vec = FFXIVClientStructs.FFXIV.Common.Math.Vector3;
using WayneComboTimer;

internal static unsafe class ScaleScenarios
{
    public static void Run(Action<bool, string> check)
    {
        GO.Table table = new() { Update = 2 };
        GO.Draw draw = new() { Scale = new() { X = 1, Y = 1, Z = 1 } };
        Character actor = default;
        GO* p = &actor.GameObject;
        p->VirtualTable = &table;
        p->DrawObject = &draw;
        p->EntityId = 7;
        p->Scale = p->VfxScale = actor.CharacterData.ModelScale = 1;
        p->HitboxRadius = 9;
        var pi = new IDalamudPluginInterface();
        var obj = new ICharacter { Address = (nint)p };
        IObjectTable objects = [obj];
        var frame = new IFramework();
        var flags = new ICondition();
        var client = new IClientState();
        var hooks = new IGameInteropProvider();
        var log = new IPluginLog();
        int notifications = 0;
        ObjectScaleController Create() => new(pi, objects, new(), frame, client, flags, hooks, log, _ => notifications++);
        var c = Create();
        ObjectScaleSettings s = new() { Enabled = true };
        void Tick() => c.Update(s);
        s.Normalize();
        Tick();
        s.Rules.Add(new() { Value = "123", Scale = .4f, ScaleVfx = true });
        obj.BaseId = 456;
        s.Touch();
        Tick();
        check(hooks.Attempts == 0, "Empty and unmatched rules allocate no hooks");
        obj.BaseId = 123;
        s.Touch();
        Tick();
        var update = ((Hook<GO.Delegates.Update>)hooks.Handles[1]).Detour;
        var name = ((Hook<GO.Delegates.GetNamePlateWorldPosition>)hooks.Handles[0]).Detour;
        Vec anchor = default;
        var pauses = Enum.GetValues<ConditionFlag>();
        for (int i = 0; i < 10000; i++)
        {
            update(p);
            name(p, &anchor);
            if (c.ActiveCount != 1 || draw.Scale.Y != .4f || p->VfxScale != .4f || anchor.Y != 4)
                throw new Exception($"Lost scale on cycle {i}");
            flags.Flag = pauses[i % pauses.Length];
            Tick(); Tick();
            if (c.ActiveCount != 0 || draw.Scale.Y != 1 || p->VfxScale != 1 || hooks.Handles.Any(h => h.IsEnabled))
                throw new Exception($"Stale scale or hook on cycle {i}");
            flags.Flag = null;
            Tick();
        }
        check(hooks.Attempts == 2 && hooks.Calls == 10000 && hooks.Handles.All(h => h.Disposals == 0),
            "10,000 suspensions reuse one nameplate and one update hook");
        frame.IsInFrameworkUpdateThread = false;
        update(p);
        name(p, &anchor);
        check(draw.Scale.Y == 1 && anchor.Y == 10, "Non-framework callbacks pass through");
        frame.IsInFrameworkUpdateThread = true;
        update(p);
        client.IsLoggedIn = false;
        Tick();
        check(c.ActiveCount == 0 && draw.Scale.Y == 1, "Logout restores scale");
        client.IsLoggedIn = true;
        Tick(); update(p);
        client.IsPvP = true;
        Tick();
        check(draw.Scale.Y == 1 && !hooks.Handles.Any(h => h.IsEnabled), "PvP pause");
        client.IsPvP = false;
        Tick(); update(p);
        objects.LocalPlayer = null;
        Tick();
        check(draw.Scale.Y == 1 && c.ActiveCount == 0, "No local player");
        objects.LocalPlayer = new();
        Tick(); update(p);
        p->EntityId = 8;
        draw.Scale.Y = .4f;
        s.Enabled = false;
        Tick();
        check(draw.Scale.Y == .4f && c.ActiveCount == 0, "Reused actor address is never restored");
        p->EntityId = 7;
        draw.Scale.Y = p->VfxScale = 1;
        s.Enabled = true;
        s.LegacyDrMode = true;
        s.Touch(); Tick(); update(p);
        name(p, &anchor);
        check(p->Scale == .4f && anchor.Y == 10 && p->HitboxRadius == 9, "Legacy scale with native height");
        s.Rules[0].Enabled = false;
        s.Touch(); Tick();
        check(p->Scale == 1 && p->HitboxRadius == 9 && hooks.Handles.All(h => !h.IsEnabled), "Last rule off");
        s.LegacyDrMode = false;
        s.Rules[0].Enabled = true;
        s.Touch(); Tick(); update(p);
        c.Dispose(); c.Dispose(); Tick();
        check(hooks.Handles.All(h => h.Disposals == 1) && c.ActiveCount == 0 && draw.Scale.Y == 1,
            "Unload releases hooks once and restores the last object");

        // A different character class may use a different native update function.
        hooks = new();
        c = Create();
        for (int i = 0; i < 100; ++i)
        {
            table.Update = 2 + i % 2;
            Tick();
            check(hooks.Handles.Count(h => h.IsEnabled) == 2 && hooks.Handles[(int)table.Update - 1].IsEnabled,
                "Only the current actor class and nameplate are enabled after travel");
            flags.Flag = ConditionFlag.BetweenAreas;
            Tick();
            flags.Flag = null;
        }
        check(hooks.Attempts == 3, "Returning to either class reuses its update hook");
        c.Dispose();
        table.Update = 2;

        // Force a partial failure after one actor has already been acquired.
        GO.Table otherTable = new() { Update = 3 };
        Character other = actor;
        other.GameObject.VirtualTable = &otherTable;
        other.GameObject.ObjectIndex = 1;
        objects.Add(new() { Address = (nint)(&other) });
        hooks = new() { FailAt = 3 };
        c = Create();
        Tick();
        check(c.ActiveCount == 0 && hooks.Handles.All(h => !h.IsEnabled), "Partial scan rollback");
        c.Dispose();
        objects.RemoveAt(1);

        pi.InstalledPlugins = [pi];
        hooks = new();
        c = Create();
        Tick();
        check(c.Blocked && hooks.Attempts == 0, "DR conflict blocks scaling before allocating");
        c.Dispose();
        pi.InstalledPlugins = [];
        foreach (int stage in new[] { 1, 2, 3, 4 })
        {
            hooks = new() { FailAt = stage <= 2 ? stage : 0, FailEnableAt = stage > 2 ? stage - 2 : 0 };
            log = new(); notifications = 0;
            c = Create();
            Tick();
            int failedAt = hooks.Attempts;
            for (int i = 0; i < 50000; i++)
            {
                flags.Flag = i % 2 == 0 ? ConditionFlag.BetweenAreas : null;
                if (i % 100 == 0) s.Touch();
                Tick();
            }
            check(failedAt > 0 && hooks.Attempts == failedAt && c.ActiveCount == 0 &&
                log.Errors == 1 && notifications == 1 && c.Status != null && hooks.Handles.All(h => !h.IsEnabled),
                $"Failure {stage}: no retries, partial hooks disabled and one notice");
            s.Enabled = false; Tick(); s.Enabled = true; Tick();
            check(c.Status == null && c.ActiveCount == 1 && hooks.Handles.Count == 2 &&
                hooks.Handles.All(h => h.IsEnabled), "Explicit toggle permits recovery");
            c.Dispose();
            check(hooks.Handles.All(h => h.Disposals == 1) && log.Warnings == 0, "Clean failure recovery");
        }
        Console.WriteLine("Lifecycle: 10,000 zone/cutscene cycles; 4 failures x 50,000 updates; manual recovery passed.");
    }
}
