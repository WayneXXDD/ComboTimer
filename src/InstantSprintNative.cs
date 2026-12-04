using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Network;
using UseActionMode = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.UseActionMode;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Framework;

namespace WayneComboTimer;

internal sealed unsafe class InstantSprintNative : SecretNativeBase
{
    private delegate void* SendPacket(NetworkModuleProxy* module, byte* packet, uint a3, uint a4);
    private readonly Func<uint> sprintAction;
    private readonly int opcode;
    private readonly SendPacket send;
    private Hook<ActionManager.Delegates.UseAction> hook = null!;
    internal InstantSprintNative(RoutineNativeSupport memory, IGameInteropProvider interop,
        Func<uint> sprintAction, Action<Exception> failure) : base(failure)
    {
        this.sprintAction = sprintAction;
        opcode = BitConverter.ToInt32(memory.Read(memory.Function(SecretSignatures.ActionOpcode) + 4, 4));
        if (opcode is <= 0 or > ushort.MaxValue) throw new InvalidOperationException("The skill packet opcode could not be validated.");
        send = Marshal.GetDelegateForFunctionPointer<SendPacket>(memory.Function(RoutineSignatures.NpcSendEvent));
        Initialize(() =>
        {
            nint address = (nint)ActionManager.MemberFunctionPointers.UseAction;
            if (!memory.IsCode(address) || !memory.IsCode((nint)ActionManager.MemberFunctionPointers.StartCooldown))
                throw new InvalidOperationException("Sprint action or cooldown bindings are unavailable in this game version.");
            hook = RoutineNativeSupport.Hook<ActionManager.Delegates.UseAction>(Lifetime, interop, address, Detour);
        });
    }
    private bool Detour(ActionManager* manager, ActionType type, uint id, ulong target, uint extra,
        UseActionMode mode, uint comboRoute, bool* areaTargeted)
    {
        if (!Active || !SecretRules.Sprint((int)type,id))
            return hook.Original(manager,type,id,target,extra,mode,comboRoute,areaTargeted);
        try
        {
            var player = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.GetLocalPlayer();
            var framework = Framework.Instance();
            if (manager == null || player == null || framework == null || framework->NetworkModuleProxy == null)
                return hook.Original(manager,type,id,target,extra,mode,comboRoute,areaTargeted);
            uint action = sprintAction();
            ushort rotation = SecretRules.Rotation(player->Rotation);
            SecretActionPacket packet = new()
            {
                Opcode = opcode, Length = 48, ActionID = action == 3 ? 4u : action,
                ActionType = action == 3 ? (byte)5 : (byte)1,
                Sequence = unchecked((ushort)(manager->LastUsedActionSequence + 1)),
                Rotation = rotation, RotationNew = rotation, TargetID = player->EntityId,
            };
            send(framework->NetworkModuleProxy,(byte*)&packet,0,0x9876543);
            if (action == 3) manager->StartCooldown((ActionType)1, action);
            // Match the source interception: suppress the ordinary queued UseAction path after sending once.
            if (areaTargeted != null) *areaTargeted = false;
            return false;
        }
        catch (Exception error)
        {
            Fault(error);
            return false;
        }
    }
}
