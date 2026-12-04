namespace WayneComboTimer;

internal static class SecretRules
{
    internal const int Count = 6;
    internal static bool NearbyAllowed(bool pauseWhenPlayersAround, bool playersAround)
        => !pauseWhenPlayersAround || !playersAround;
    internal static readonly string[] Names = ["Walkable Casting", "Fishing Animation", "Instant Sprint", "Instant Return", "No Clip Mode", "Instant Teleport"];
    internal static bool Sprint(int type, uint id) => type == 5 && id == 4 || type == 1 && id == 3;
    internal static uint SprintAction(int territoryUse, int gatheringJobIndex, uint normal)
        => territoryUse == 49 ? 31314u : territoryUse == 60 && gatheringJobIndex >= 0 ? 43357u : normal;
    internal static bool Fishing(bool enabled, bool fishing, bool pauseAroundPlayers, bool playersAround)
        => enabled && fishing && !(pauseAroundPlayers && playersAround);
    internal static ushort Rotation(float rotation)
        => (ushort)Math.Clamp((rotation + MathF.PI) * 10430.2195f, 0f, 65535f);
    internal static uint PathHash(ReadOnlySpan<byte> path)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in path)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
        }
        return ~crc;
    }
}
