namespace WayneComboTimer;

// Only the frame which received the initial press can write a drag. Sharing a mouse button
// or receiving a programmatic rebase does not grant ownership to the other frame.
internal sealed class PlacementDragOwner
{
    internal int Active { get; private set; }
    internal void BeginFrame(bool down) { if (!down) Active = 0; }
    internal void Claim(int frame, bool pressed, bool hovered)
    { if (Active == 0 && pressed && hovered) Active = frame; }
    internal bool Owns(int frame) => Active == frame;
    internal bool AllowsMove(int frame) => Active == 0 || Active == frame;
    internal void Release(int frame) { if (Active == frame) Active = 0; }
    internal void Reset() => Active = 0;
}
