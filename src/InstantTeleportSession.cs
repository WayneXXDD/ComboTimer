using System.Numerics;
using System.Runtime.InteropServices;

namespace WayneComboTimer;

internal readonly record struct TeleportPlayer(ulong ObjectId, uint EntityId, uint Territory, Vector3 Position, float Rotation)
{
    internal bool SameActor(TeleportPlayer other) => ObjectId == other.ObjectId && EntityId == other.EntityId && Territory == other.Territory;
    internal bool Valid => EntityId is not 0 and not 0xe0000000 && ObjectId != 0 &&
        float.IsFinite(Position.X) && float.IsFinite(Position.Y) && float.IsFinite(Position.Z) && float.IsFinite(Rotation);
}
internal readonly record struct TeleportCommand(int Id, int P1, int P2, int P3, int P4);
internal sealed record TeleportAttempt(TeleportPlayer Player, TeleportCommand Command, long Due, long Deadline);
internal sealed class InstantTeleportSession
{
    internal const uint OwnPacketMarker = 0x9876543;
    internal const int TimeoutMs = 10000;
    private readonly object sync = new();
    private TeleportAttempt? attempt;
    private bool dispatched;
    internal bool InFlight { get { lock(sync) return attempt is not null; } }
    internal static bool StartCommand(int id) => id is 202 or 211;
    internal static bool FailureLog(uint id) => id == 4000 || id is >= 1661 and <= 1672;
    internal bool Begin(TeleportPlayer player, TeleportCommand command, long now, bool nearby)
    {
        lock(sync)
        {
            if (attempt is not null || !player.Valid || !StartCommand(command.Id)) return false;
            attempt = new(player,command,now + (nearby ? 750 : 0),now + TimeoutMs);
            dispatched = false;
            return true;
        }
    }
    internal bool TryDispatch(long now, TeleportPlayer? player, out TeleportAttempt? ready)
    {
        lock(sync)
        {
            ready = null;
            if (attempt is null || dispatched || now < attempt.Due || now >= attempt.Deadline ||
                player is not { } current || !current.Valid || !attempt.Player.SameActor(current)) return false;
            dispatched = true; ready = attempt; return true;
        }
    }
    internal bool Invalid(long now, TeleportPlayer? player)
    {
        lock(sync) return attempt is not null && (now >= attempt.Deadline || player is not { } current ||
            !current.Valid || !attempt.Player.SameActor(current));
    }
    internal TeleportPlayer? Stop()
    {
        lock(sync) { var old=attempt?.Player; attempt=null; dispatched=false; return old; }
    }
    internal bool BlockPosition(int opcode, int positionOpcode, uint marker)
    {
        lock(sync) return attempt is not null && marker != OwnPacketMarker && opcode == positionOpcode;
    }
}
// The source payload length is 40, independent of the 32-byte client-side header.
// Storage must include all three coordinates at offset 40..51.
[StructLayout(LayoutKind.Explicit, Size = 52)]
internal struct SecretPositionPacket
{
    [FieldOffset(0)] public int Opcode;
    [FieldOffset(8)] public uint Length;
    [FieldOffset(32)] public float Rotation;
    [FieldOffset(36)] public uint Move;
    [FieldOffset(40)] public Vector3 Position;
}
