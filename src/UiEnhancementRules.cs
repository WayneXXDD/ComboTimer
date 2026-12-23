namespace WayneComboTimer;

public sealed class DyePreviewSettings
{
    public bool Enabled { get; set; }
}

public sealed class ImeSettings
{
    public bool Enabled { get; set; }
    public float Scale { get; set; } = 2f;
    internal void Normalize()
    {
        if (!float.IsFinite(Scale) || Scale < .1f || Scale > 10f) Scale = 2f;
    }
}

internal readonly record struct UiGeometry(ushort Width, ushort Height, float X, float Y, float ScaleX, float ScaleY);
internal readonly record struct UiPatch(ushort? Width = null, ushort? Height = null,
    float? X = null, float? Y = null, float? ScaleX = null, float? ScaleY = null)
{
    internal UiGeometry Apply(UiGeometry value) => new(Width ?? value.Width, Height ?? value.Height,
        X ?? value.X, Y ?? value.Y, ScaleX ?? value.ScaleX, ScaleY ?? value.ScaleY);
}

// Restore only the fields we changed, and only while they still contain our last written value.
internal sealed class UiGeometryLease
{
    private readonly UiGeometry original;
    private UiGeometry applied;
    internal UiGeometryLease(UiGeometry original) { this.original = original; applied = original; }
    private UiPatch owned;
    internal UiGeometry Apply(UiGeometry current, UiPatch patch)
    {
        owned = patch;
        applied = patch.Apply(current);
        return applied;
    }
    internal UiGeometry Restore(UiGeometry current) => new(
        owned.Width.HasValue && current.Width == applied.Width ? original.Width : current.Width,
        owned.Height.HasValue && current.Height == applied.Height ? original.Height : current.Height,
        owned.X.HasValue && current.X == applied.X ? original.X : current.X,
        owned.Y.HasValue && current.Y == applied.Y ? original.Y : current.Y,
        owned.ScaleX.HasValue && current.ScaleX == applied.ScaleX ? original.ScaleX : current.ScaleX,
        owned.ScaleY.HasValue && current.ScaleY == applied.ScaleY ? original.ScaleY : current.ScaleY);
}

internal static class DyePreviewLayout
{
    internal static ushort? WindowWidth(ushort width) => width switch
    { 654 => 754, 640 => 740, 649 => 749, 646 => 746, _ => null };

    internal static UiPatch? AddonNode(uint id) => id switch
    {
        70 => new(Y: 56),
        71 => new(330, 550, -6, 1),
        17 => new(Width: 386),
        >= 72 and <= 80 => new(X: 24 + 28 * (id - 72), Y: 556),
        _ => null,
    };
    internal static UiPatch? PreviewNode(uint id) => id switch
    { 3 or 5 => new(330, 550), 4 => new(322, 542), _ => null };
}
