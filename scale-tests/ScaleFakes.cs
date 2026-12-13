// Only compiled into the offline test executable. Run the actual controller against
// scratch objects and managed delegates, with no live game or native hook installation.
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using GO = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using Vec = FFXIVClientStructs.FFXIV.Common.Math.Vector3;
using Num = System.Numerics.Vector3;

namespace Dalamud.Game.ClientState.Conditions
{
    public enum ConditionFlag { BetweenAreas, BetweenAreas51, WatchingCutscene, WatchingCutscene78, OccupiedInCutSceneEvent }
}
namespace Dalamud.Game.ClientState.Objects.Types
{
    public sealed class ICharacter
    {
        public nint Address;
        public ICharacter Name => this;
        public string TextValue => "Dummy";
        public uint BaseId = 123;
        public ulong GameObjectId = 7;
    }
}
namespace Dalamud.Plugin
{
    public sealed class IDalamudPluginInterface
    {
        public IDalamudPluginInterface[] InstalledPlugins = [];
        public bool IsLoaded => true;
        public string InternalName => "DailyRoutines";
        public IDalamudPluginInterface GetIpcSubscriber<T, U>(string key) => this;
        public bool? InvokeFunc(string key) => true;
    }
}
namespace Dalamud.Hooking
{
    public abstract class Handle : IDisposable
    {
        public bool IsEnabled, FailEnable;
        public int Disposals;
        public void Enable()
        {
            if (FailEnable) { FailEnable = false; throw new Exception("simulated enable failure"); }
            if (Disposals != 0) throw new Exception("stale hook");
            IsEnabled = true;
        }
        public void Disable() => IsEnabled = false;
        public void Dispose() { Disable(); Disposals++; }
    }
    public sealed class Hook<T>(T original, T detour) : Handle where T : Delegate
    {
        public readonly T Original = original, Detour = detour;
    }
}
namespace Dalamud.Plugin.Services
{
    public sealed class IObjectTable : List<ICharacter>
    {
        public object? LocalPlayer = new();
        public int Length => Count;
        public nint GetObjectAddress(int index) => this[index].Address;
    }
    public sealed class ITargetManager { public ICharacter? Target; }
    public sealed class IFramework { public bool IsInFrameworkUpdateThread = true; }
    public sealed class IClientState { public bool IsLoggedIn = true, IsPvP; }
    public sealed class ICondition
    {
        public ConditionFlag? Flag;
        public bool this[ConditionFlag flag] => Flag == flag;
    }
    public sealed class IPluginLog
    {
        public int Errors, Warnings;
        public void Error(Exception e, string text) => Errors++;
        public void Warning(Exception e, string text) => Warnings++;
    }
    public sealed unsafe class IGameInteropProvider
    {
        public int Attempts, FailAt, FailEnableAt, Calls;
        public List<Handle> Handles = [];
        private void Update(GO* actor) => Calls++;
        private Vec* Nameplate(GO* actor, Vec* output) { output->Y = actor->Position.Y + 10; return output; }
        public Hook<T> HookFromAddress<T>(nint address, T detour) where T : Delegate
        {
            if (++Attempts == FailAt) throw new InvalidOperationException("simulated buffer allocation failure");
            Delegate original = typeof(T) == typeof(GO.Delegates.Update)
                ? new GO.Delegates.Update(Update) : new GO.Delegates.GetNamePlateWorldPosition(Nameplate);
            var hook = new Hook<T>((T)original, detour) { FailEnable = Attempts == FailEnableAt };
            Handles.Add(hook);
            return hook;
        }
    }
}
namespace FFXIVClientStructs.FFXIV.Common.Math
{
    public struct Vector3
    {
        public float X,Y,Z;
        public static explicit operator Num(Vector3 v) => new(v.X,v.Y,v.Z);
        public static explicit operator Vec(Num v) => new() { X=v.X,Y=v.Y,Z=v.Z };
    }
}
namespace FFXIVClientStructs.FFXIV.Client.Game.Character
{
    public struct Character
    {
        public GO GameObject;
        public Model ModelContainer;
        public Data CharacterData;
        public struct Model { public int ModelCharaId, ModelSkeletonId; }
        public struct Data { public float ModelScale; }
    }
}
namespace FFXIVClientStructs.FFXIV.Client.Game.Object
{
    public unsafe struct GameObject
    {
        public static class Delegates
        {
            public delegate void Update(GO* actor);
            public delegate Vec* GetNamePlateWorldPosition(GO* actor, Vec* output);
        }
        public static class MemberFunctionPointers { public const int GetNamePlateWorldPosition = 1; }
        public struct Table { public nint Update; }
        public struct Draw
        {
            public Vec Scale;
            public bool IsTransformChanged;
            public void NotifyTransformChanged() => IsTransformChanged = true;
        }
        public int ObjectIndex;
        public uint EntityId;
        public Vec Position;
        public float Scale, VfxScale, HitboxRadius;
        public Table* VirtualTable;
        public Draw* DrawObject;
        public ulong GetGameObjectId() => EntityId;
        public bool IsReadyToDraw() => true;
        public void EnableDraw() { }
        public void DisableDraw() { }
    }
}
