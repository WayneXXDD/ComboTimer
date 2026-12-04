using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Application.Network;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Network;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace WayneComboTimer;

internal sealed unsafe class InstantTeleportNative : SecretNativeBase
{
    private delegate void* SendPacket(NetworkModuleProxy* module, byte* packet, uint a3, uint a4);
    private delegate ushort ZoneMoveState(byte* instance);
    private readonly Func<bool> allowed, nearby;
    private readonly Func<TeleportPlayer?> snapshot;
    private readonly InstantTeleportSession session=new();
    private readonly ConcurrentQueue<TeleportPlayer> recoveries=new();
    private readonly HashSet<nint> seenLogs=[];
    private readonly SendPacket send;
    private readonly ZoneMoveState moveState;
    private readonly nint moveStateInstance;
    private readonly int opcode;
    private Hook<GameMain.Delegates.ExecuteCommand> commandHook=null!;
    private Hook<ZoneClient.Delegates.SendPacket> packetHook=null!;
    private Hook<ActionManager.Delegates.UseActionLocation> actionHook=null!;
    private Hook<RaptureLogModule.Delegates.Update> logHook=null!;
    internal InstantTeleportNative(RoutineNativeSupport memory, IGameInteropProvider interop,
        Func<bool> allowed, Func<TeleportPlayer?> snapshot, Func<bool> nearby, Action<Exception> failure) : base(failure)
    {
        this.allowed=allowed; this.snapshot=snapshot; this.nearby=nearby;
        opcode=BitConverter.ToInt32(memory.Read(memory.Function("C7 44 24 ?? ?? ?? ?? ?? F7 D9")+4,4));
        if (opcode is <=0 or >ushort.MaxValue) throw new InvalidOperationException("The movement packet opcode could not be validated.");
        send=Marshal.GetDelegateForFunctionPointer<SendPacket>(memory.Function(RoutineSignatures.NpcSendEvent));
        moveState=Marshal.GetDelegateForFunctionPointer<ZoneMoveState>(memory.Function("E8 ?? ?? ?? ?? 66 83 C8 40"));
        nint instruction=memory.Function("48 8D 0D ?? ?? ?? ?? E9 ?? ?? ?? ?? CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC 48 89 5C 24 ?? 57 48 83 EC ?? 48 8B B9");
        byte[] lea=memory.Read(instruction,7);
        if (lea[0]!=0x48 || lea[1]!=0x8d || lea[2]!=0x0d) throw new InvalidOperationException("The movement state address has changed.");
        moveStateInstance=instruction+7+BitConverter.ToInt32(lea,3);
        memory.Read(moveStateInstance,1);
        Initialize(() =>
        {
            nint command=(nint)GameMain.MemberFunctionPointers.ExecuteCommand;
            nint packet=(nint)ZoneClient.MemberFunctionPointers.SendPacket;
            nint action=(nint)ActionManager.MemberFunctionPointers.UseActionLocation;
            nint log=(nint)RaptureLogModule.MemberFunctionPointers.Update;
            if (!memory.IsCode(command) || !memory.IsCode(packet) || !memory.IsCode(action) || !memory.IsCode(log))
                throw new InvalidOperationException("Teleport bindings are unavailable in this game version.");
            commandHook=RoutineNativeSupport.Hook<GameMain.Delegates.ExecuteCommand>(Lifetime,interop,command,Command);
            packetHook=RoutineNativeSupport.Hook<ZoneClient.Delegates.SendPacket>(Lifetime,interop,packet,Packet);
            actionHook=RoutineNativeSupport.Hook<ActionManager.Delegates.UseActionLocation>(Lifetime,interop,action,ActionLocation);
            logHook=RoutineNativeSupport.Hook<RaptureLogModule.Delegates.Update>(Lifetime,interop,log,LogUpdate);
        });
    }
    public override bool Active
    {
        get => base.Active;
        set { base.Active=value; if (!value) Stop(true); }
    }
    private void Stop(bool recover)
    {
        var owner=session.Stop();
        if (recover && owner is { } player) recoveries.Enqueue(player);
    }
    private void FlushRecovery()
    {
        while (recoveries.TryDequeue(out var owner))
            if (snapshot() is { } player && owner.SameActor(player) && player.Valid)
                SendPosition(player,player.Position);
    }
    private bool Command(int command,int p1,int p2,int p3,int p4)
    {
        if (command==201)
        {
            try { return commandHook.Original(command,p1,p2,p3,p4); }
            finally { Stop(false); }
        }
        if (command==204 && session.InFlight) Stop(true);
        if (!Active || !InstantTeleportSession.StartCommand(command))
            return commandHook.Original(command,p1,p2,p3,p4);
        try
        {
            if (!allowed() || snapshot() is not { } player || !player.Valid)
                return commandHook.Original(command,p1,p2,p3,p4);
            if (session.InFlight) return false;
            FlushRecovery();
            Vector3 below=InstantTeleportGround.BelowGround(player.Position);
            RememberLogs(RaptureLogModule.Instance());
            if (!session.Begin(player,new(command,p1,p2,p3,p4),Environment.TickCount64,nearby())) return false;
            SendPosition(player,below);
            return false;
        }
        catch (Exception error) { Fault(error); return false; }
    }
    private void SendPosition(TeleportPlayer player, Vector3 position)
    {
        var framework=Framework.Instance();
        if (framework==null || framework->NetworkModuleProxy==null)
            throw new InvalidOperationException("The zone connection is unavailable.");
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new InvalidOperationException("Teleport position is invalid.");
        SecretPositionPacket packet=new()
        {
            Opcode=opcode, Length=40, Rotation=player.Rotation, Position=position,
            Move=(uint)(moveState((byte*)moveStateInstance)%4)<<16,
        };
        send(framework->NetworkModuleProxy,(byte*)&packet,0,InstantTeleportSession.OwnPacketMarker);
    }
    private bool Packet(ZoneClient* client,nint packet,uint a3,uint a4,bool prioritize)
    {
        if (packet!=0 && Active && session.BlockPosition(*(ushort*)packet,opcode,a4)) return false;
        return packetHook.Original(client,packet,a3,a4,
            a4==InstantTeleportSession.OwnPacketMarker || prioritize);
    }
    private bool ActionLocation(ActionManager* manager,ActionType type,uint id,ulong target,Vector3* location,uint extra,byte a7)
    {
        if (Active && session.InFlight && (int)type==1 && id==5) return false;
        return actionHook.Original(manager,type,id,target,location,extra,a7);
    }
    private void RememberLogs(RaptureLogModule* module)
    {
        seenLogs.Clear();
        if (module==null) return;
        foreach (ref var item in module->LogMessageQueue) seenLogs.Add((nint)Unsafe.AsPointer(ref item));
    }
    private void LogUpdate(RaptureLogModule* module)
    {
        try
        {
            if (module!=null && session.InFlight)
                foreach (ref var item in module->LogMessageQueue)
                    if (!seenLogs.Contains((nint)Unsafe.AsPointer(ref item)) && InstantTeleportSession.FailureLog(item.LogMessageId))
                    { Stop(true); break; }
        }
        catch (Exception error) { Fault(error); }
        // This observer never consumes or edits the game's messages.
        logHook.Original(module);
        try { if (session.InFlight) RememberLogs(module); else seenLogs.Clear(); }
        catch (Exception error) { Fault(error); }
    }
    public override void Tick(long now)
    {
        var player=snapshot();
        if (session.InFlight && (!Active || !allowed() || session.Invalid(now,player))) Stop(true);
        FlushRecovery();
        if (!Active || !session.TryDispatch(now,player,out var request) || request is null) return;
        var command=request.Command;
        // Call Original once; the hook cannot intercept its own deferred request.
        commandHook.Original(command.Id,command.P1,command.P2,command.P3,command.P4);
        var local=Control.GetLocalPlayer();
        var manager=ActionManager.Instance();
        if (!Active || local==null || manager==null || local->EntityId!=request.Player.EntityId) { Stop(true); return; }
        Vector3 location=default;
        manager->UseActionLocation((ActionType)5,7,request.Player.EntityId,&location);
    }
    public override void Dispose()
    {
        Active=false;
        try { FlushRecovery(); }
        finally { seenLogs.Clear(); base.Dispose(); }
    }
}
