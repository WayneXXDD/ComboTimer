using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Network;
using FFXIVClientStructs.FFXIV.Client.System.Framework;

namespace WayneComboTimer;

internal sealed unsafe class RepairNative : IDisposable
{
    private delegate void* SendEvent(NetworkModuleProxy* module, byte* packet, uint a, uint b);
    private readonly RoutineHookLifetime lifetime = new();
    private Hook<GameMain.Delegates.ExecuteCommand> command = null!;
    private SendEvent sender = null!;
    private int opcode;
    internal volatile bool Active;
    internal void Initialize(RoutineNativeSupport memory, IGameInteropProvider interop)
    {
        // Decode the current client's immediate value; never pin an opcode to a game patch.
        opcode = BitConverter.ToInt32(memory.Read(memory.Function(RoutineSignatures.NpcEventOpcode),8),4);
        if (opcode is <= 0 or > ushort.MaxValue) throw new InvalidOperationException("The EventStart opcode is invalid.");
        sender = Marshal.GetDelegateForFunctionPointer<SendEvent>(memory.Function(RoutineSignatures.NpcSendEvent));
        command = RoutineNativeSupport.Hook<GameMain.Delegates.ExecuteCommand>(lifetime,interop,
            (nint)GameMain.MemberFunctionPointers.ExecuteCommand,Command);
        lifetime.Enable();
    }
    private bool Command(int value, int a, int b, int c, int d)
    {
        bool result = command.Original(value,a,b,c,d);
        if (Active && value is 1600 or 1601 or 1602 or 2800) command.Original(830,0,0,0,0);
        return result;
    }
    internal bool Open(uint playerEntityId)
    {
        var framework = Framework.Instance();
        if (!Active || framework == null || framework->NetworkModuleProxy == null || playerEntityId is 0 or 0xe0000000) return false;
        var packet = new EventStart { Opcode=opcode, Length=32, EventObjectId=playerEntityId, EventId=720915 };
        sender(framework->NetworkModuleProxy,(byte*)&packet,0,159868227);
        return true;
    }
    public void Dispose() { Active=false; lifetime.Dispose(); }

    [StructLayout(LayoutKind.Explicit,Size=52)]
    internal struct EventStart
    {
        [FieldOffset(0)] internal int Opcode;
        [FieldOffset(8)] internal uint Length;
        [FieldOffset(32)] internal ulong EventObjectId;
        [FieldOffset(40)] internal uint EventId;
        [FieldOffset(44)] internal uint Category;
        [FieldOffset(48)] internal uint Param;
    }
}
