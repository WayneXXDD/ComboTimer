namespace WayneComboTimer;

public sealed class SecretSettings
{
    public bool WalkableCasting { get; set; }
    public FishingAnimationSettings Fishing { get; set; } = new();
    public bool InstantSprint { get; set; }
    public bool InstantReturn { get; set; }
    public bool NoClipMode { get; set; }
    public void Normalize() => Fishing ??= new();
    internal bool Enabled(int feature) => feature switch
    { 0 => WalkableCasting, 1 => Fishing.Enabled, 2 => InstantSprint, 3 => InstantReturn, 4 => NoClipMode, _ => false };
    internal void SetEnabled(int feature, bool value)
    {
        switch (feature)
        {
            case 0: WalkableCasting = value; break;
            case 1: Fishing.Enabled = value; break;
            case 2: InstantSprint = value; break;
            case 3: InstantReturn = value; break;
            case 4: NoClipMode = value; break;
        }
    }
}
public sealed class FishingAnimationSettings
{
    public bool Enabled { get; set; }
    public bool PauseWhenPlayersAround { get; set; } = true;
}
