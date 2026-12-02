using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

namespace WayneComboTimer;

public enum ObjectScaleMatch { Name, DataId, ObjectId, ModelCharaId, ModelSkeletonId }

public sealed class ObjectScaleRule
{
    public bool Enabled { get; set; } = true;
    public string Note { get; set; } = "";
    public ObjectScaleMatch Match { get; set; } = ObjectScaleMatch.DataId;
    public string Value { get; set; } = "";
    public float Scale { get; set; } = 1;
    public bool FollowNameplate { get; set; } = true;
    public float NameplateOffsetY { get; set; }
    public bool ScaleVfx { get; set; }
}

public sealed class ObjectScaleSettings
{
    public bool Enabled { get; set; }
    public bool LegacyDrMode { get; set; }
    public bool DrImportComplete { get; set; }
    public string DrImportMessage { get; set; } = "";
    public List<ObjectScaleRule> Rules { get; set; } = [];
    private int revision;
    private CompiledScaleRule[] compiled = [];
    [JsonIgnore] public int Revision => Volatile.Read(ref revision);
    internal CompiledScaleRule[] Snapshot => Volatile.Read(ref compiled);
    public void Touch()
    {
        Volatile.Write(ref compiled, Rules.Take(256).Select(CompiledScaleRule.Compile).OfType<CompiledScaleRule>().ToArray());
        Interlocked.Increment(ref revision);
    }
    internal void Normalize()
    {
        Rules ??= [];
        DrImportMessage ??= "";
        Rules.RemoveAll(r => r is null);
        if (Rules.Count > 256) Rules.RemoveRange(256, Rules.Count - 256);
        foreach (var r in Rules)
        {
            r.Note ??= ""; r.Value ??= "";
            if (!Enum.IsDefined(r.Match)) r.Match = ObjectScaleMatch.Name;
            r.Scale = ObjectScaleMath.ValidScale(r.Scale);
            r.NameplateOffsetY = ObjectScaleMath.ValidOffset(r.NameplateOffsetY);
        }
        Touch();
    }
}

internal readonly record struct ScaleSubject(string Name, uint DataId, ulong ObjectId, int ModelCharaId, int ModelSkeletonId);
internal sealed record ScaleTarget(ScaleSubject Subject);
internal sealed record CompiledScaleRule(ObjectScaleMatch Match, string Name, ulong Number,
    float Scale, bool FollowNameplate, float NameplateOffsetY, bool ScaleVfx)
{
    internal bool Matches(in ScaleSubject s) => Match switch
    {
        ObjectScaleMatch.Name => string.Equals(s.Name, Name, StringComparison.Ordinal),
        ObjectScaleMatch.DataId => s.DataId == Number,
        ObjectScaleMatch.ObjectId => s.ObjectId == Number,
        ObjectScaleMatch.ModelCharaId => s.ModelCharaId >= 0 && (ulong)s.ModelCharaId == Number,
        ObjectScaleMatch.ModelSkeletonId => s.ModelSkeletonId >= 0 && (ulong)s.ModelSkeletonId == Number,
        _ => false
    };

    internal static CompiledScaleRule? Compile(ObjectScaleRule r)
    {
        if (!r.Enabled || !Enum.IsDefined(r.Match) || string.IsNullOrWhiteSpace(r.Value)) return null;
        var name = r.Value.Trim();
        ulong number = 0;
        if (r.Match != ObjectScaleMatch.Name)
        {
            bool hex = name.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            if (!ulong.TryParse(hex ? name.AsSpan(2) : name.AsSpan(),
                hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out number)) return null;
            if (r.Match == ObjectScaleMatch.DataId && (number == 0 || number > uint.MaxValue)) return null;
            if (r.Match is ObjectScaleMatch.ModelCharaId or ObjectScaleMatch.ModelSkeletonId && number > int.MaxValue) return null;
        }
        return new(r.Match, name, number, ObjectScaleMath.ValidScale(r.Scale),
            r.FollowNameplate, ObjectScaleMath.ValidOffset(r.NameplateOffsetY), r.ScaleVfx);
    }
}

internal static class ObjectScaleMath
{
    internal static float ValidScale(float value) => float.IsFinite(value) ? Math.Clamp(value, .05f, 5f) : 1;
    internal static float ValidOffset(float value) => float.IsFinite(value) ? Math.Clamp(value, -20, 20) : 0;
    internal static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    internal static bool Near(Vector3 a, Vector3 b) => Finite(a) && Finite(b) && Vector3.DistanceSquared(a, b) < .00000001f;
    internal static float NameplateY(float groundY, float nativeY, CompiledScaleRule rule)
    {
        if (!float.IsFinite(groundY) || !float.IsFinite(nativeY)) return nativeY;
        var result = groundY + (nativeY - groundY) * (rule.FollowNameplate ? rule.Scale : 1) + rule.NameplateOffsetY;
        return float.IsFinite(result) ? result : nativeY;
    }
}

// Own only our last write. Restoring never overwrites a value changed by another owner.
internal sealed class RenderScaleLease
{
    internal Vector3 Natural { get; private set; }
    internal Vector3 Applied { get; private set; }
    private bool owns;
    private int updateDepth;
    internal bool Updating => updateDepth > 0;
    internal bool BeginUpdate() => updateDepth++ == 0;
    internal bool EndUpdate()
    {
        if (updateDepth <= 0) throw new InvalidOperationException("Unbalanced scale update.");
        return --updateDepth == 0;
    }
    internal Vector3 Apply(Vector3 natural, float factor)
    {
        Natural = natural; Applied = natural * ObjectScaleMath.ValidScale(factor);
        if (!ObjectScaleMath.Finite(Applied)) Applied = natural;
        owns = true;
        return Applied;
    }
    internal bool Restore(Vector3 current, out Vector3 natural)
    {
        natural = Natural;
        bool restore = owns && ObjectScaleMath.Near(current, Applied);
        owns = false;
        return restore;
    }
}
