namespace WayneComboTimer;

internal readonly record struct LegacyScaleValues(float Scale, float ModelScale, float VfxScale, float Radius);
internal readonly record struct LegacyScaleChange(LegacyScaleValues Values, bool RebuildModel);

// Own implementation of the legacy sequence: set object scale, then request a redraw.
// A separate radius setting is not introduced. Preserve the radius captured before our scale.
internal sealed class LegacyDrScaleLease
{
    private LegacyScaleValues original, applied;
    private bool owns, modelOwned, vfxOwned;
    internal float Radius => original.Radius;
    private static bool Same(float a, float b) => float.IsFinite(a) && float.IsFinite(b) && MathF.Abs(a - b) < .00001f;

    internal LegacyScaleChange Apply(LegacyScaleValues current, CompiledScaleRule rule)
    {
        bool model = rule.Match is ObjectScaleMatch.ModelCharaId or ObjectScaleMatch.ModelSkeletonId;
        if (!owns) original = current;
        else if (!Same(current.Scale, applied.Scale))
            original = current with
            {
                ModelScale = modelOwned && Same(current.ModelScale, applied.ModelScale) ? original.ModelScale : current.ModelScale,
                VfxScale = vfxOwned && Same(current.VfxScale, applied.VfxScale) ? original.VfxScale : current.VfxScale,
                Radius = original.Radius
            };
        float scale = original.Scale * rule.Scale;
        if (!float.IsFinite(scale) || scale <= 0 || !float.IsFinite(original.Radius) || original.Radius < 0)
            throw new InvalidOperationException("Invalid native scale state.");
        var desired = current with
        {
            Scale = scale,
            ModelScale = model ? scale : current.ModelScale,
            VfxScale = rule.ScaleVfx ? scale : current.VfxScale,
            Radius = original.Radius
        };
        bool rebuild = !Same(current.Scale, desired.Scale) || (model && !Same(current.ModelScale, desired.ModelScale));
        applied = desired; owns = true; modelOwned = model; vfxOwned = rule.ScaleVfx;
        return new(desired, rebuild);
    }

    internal LegacyScaleChange Restore(LegacyScaleValues current, bool sameModel)
    {
        if (!owns) return new(current, false);
        var restored = current with
        {
            Scale = Same(current.Scale, applied.Scale) ? original.Scale : current.Scale,
            ModelScale = sameModel && modelOwned && Same(current.ModelScale, applied.ModelScale) ? original.ModelScale : current.ModelScale,
            VfxScale = sameModel && vfxOwned && Same(current.VfxScale, applied.VfxScale) ? original.VfxScale : current.VfxScale,
            Radius = sameModel && (Same(current.Scale, applied.Scale) || Same(current.Radius, applied.Radius)) ? original.Radius : current.Radius
        };
        owns = false;
        return new(restored, !Same(current.Scale, restored.Scale) ||
            (sameModel && modelOwned && !Same(current.ModelScale, restored.ModelScale)));
    }
}
