using System.Runtime.InteropServices;

namespace WayneComboTimer;

// Matches OmenTools UseActionPacket. Header length is 48; final target field extends the structure to 56.
[StructLayout(LayoutKind.Explicit, Size = 56)]
internal struct SecretActionPacket
{
    [FieldOffset(0)] internal int Opcode;
    [FieldOffset(8)] internal uint Length;
    [FieldOffset(32)] internal uint ActionID;
    [FieldOffset(36)] internal byte CastBuff;
    [FieldOffset(37)] internal byte ActionType;
    [FieldOffset(38)] internal ushort Sequence;
    [FieldOffset(40)] internal ushort Rotation;
    [FieldOffset(42)] internal ushort RotationNew;
    [FieldOffset(44)] internal ushort Charge;
    [FieldOffset(46)] internal ushort ExtraParam;
    [FieldOffset(48)] internal ulong TargetID;
}
