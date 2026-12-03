using System.Text.Json;

namespace WayneComboTimer;

public sealed class DyePreviewSettings
{
    public bool Enabled { get; set; }
}

public sealed class ImeSettings
{
    public bool Enabled { get; set; }
    public float Scale { get; set; } = 2f;
    public bool ImportComplete { get; set; }
    public string ImportMessage { get; set; } = "";
    internal void Normalize()
    {
        if (!float.IsFinite(Scale) || Scale < .1f || Scale > 10f) Scale = 2f;
        ImportMessage ??= "";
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

internal static class ImeConfigImport
{
    internal static float? Parse(string json)
    {
        if (json.Length > 65536) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("Scale", out var property) ||
                property.ValueKind != JsonValueKind.Number || !property.TryGetSingle(out float value) ||
                !float.IsFinite(value) || value < .1f || value > 10f) return null;
            return value;
        }
        catch (JsonException) { return null; }
    }

    internal static bool ApplyOnce(ImeSettings settings, IReadOnlyList<float> candidates)
    {
        if (settings.ImportComplete) return false;
        settings.ImportComplete = true;
        if (settings.Scale != 2f)
        { settings.ImportMessage = "保留目前的 Nexus 輸入法倍率，未自動覆寫。"; return true; }
        var distinct = candidates.Where(s => float.IsFinite(s) && s >= .1f && s <= 10).Distinct().ToArray();
        if (distinct.Length == 1)
        {
            settings.Scale = distinct[0];
            settings.ImportMessage = $"已匯入 DR / FDR 的輸入法倍率 {settings.Scale:0.##}x。功能開關保持原狀。";
        }
        else settings.ImportMessage = distinct.Length > 1
            ? "DR / FDR 有不同的輸入法倍率，未自動選擇；請在此設定。"
            : "未找到可用的 DR / FDR 輸入法倍率，目前使用 2x。";
        return true;
    }

    internal static bool ReadOnce(ImeSettings settings, string? root)
    {
        if (settings.ImportComplete) return false;
        var values = new List<float>();
        if (root is not null)
            foreach (string source in new[] { "DailyRoutines", "FuckDailyRoutines" })
            {
                try
                {
                    string directory = Path.Combine(root, source);
                    string file = Path.Combine(directory, "LargerIME.json");
                    if (!File.Exists(file) ||
                        (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                        (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (stream.Length > 65536) continue;
                    using var reader = new StreamReader(stream);
                    if (Parse(reader.ReadToEnd()) is { } value) values.Add(value);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        return ApplyOnce(settings, values);
    }
}
