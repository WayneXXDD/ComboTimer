using System.Globalization;
using System.Text;
using System.Text.Json;

namespace WayneComboTimer;

internal sealed record DrScaleImportResult(IReadOnlyList<ObjectScaleRule> Rules, int Skipped,
    int RadiusSettingsIgnored, string Message, bool Found)
{
    internal bool CanImport => Rules.Count != 0;
}

internal static class DrScaleImport
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly string[] ModuleNames = ["CustomizeGameObjectScale", "CustomizeGameObject"];

    internal static DrScaleImportResult Parse(string text)
    {
        try
        {
            if (text.Length > MaxBytes) return Error("DR 匯出內容過大。");
            text = text.Trim().TrimStart('\uFEFF');
            if (!text.StartsWith('{') && !text.StartsWith('['))
                text = Utf8.GetString(Convert.FromBase64String(text)).Trim().TrimStart('\uFEFF');
            if (Utf8.GetByteCount(text) > MaxBytes) return Error("DR 設定內容過大。");
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 32 });
            var root = doc.RootElement;
            var rows = root;
            if (root.ValueKind == JsonValueKind.Object && Try(root, "CustomizePresets", out var presets))
                rows = presets;
            if (rows.ValueKind == JsonValueKind.Object && Try(rows, "$values", out var values))
                rows = values;
            IEnumerable<JsonElement> source = rows.ValueKind == JsonValueKind.Array ? rows.EnumerateArray() :
                rows.ValueKind == JsonValueKind.Object && Try(rows, "Type", out _) ? [rows] : [];
            var converted = new List<ObjectScaleRule>();
            int skipped = 0, radius = 0;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in source)
            {
                if (Try(row, "RadiusOffset", out _)) radius++;
                var item = ConvertRule(row);
                if (item is null || converted.Count >= 256 || !keys.Add(Key(item))) { skipped++; continue; }
                converted.Add(item);
            }
            if (converted.Count == 0) return new([], skipped, radius,
                "沒有找到可匯入的 DR 大小規則；目前規則保持不變。", true);
            return new(converted.AsReadOnly(), skipped, radius,
                $"可匯入 {converted.Count} 筆大小規則" + (skipped == 0 ? "。" : $"，略過 {skipped} 筆重複、不支援或無效規則。") +
                " 半徑不匯入；縮放方式沿用目前選擇。", true);
        }
        catch (Exception error) when (error is JsonException or FormatException or DecoderFallbackException)
        { return Error("無法辨識 DR 設定／匯出文字，尚未修改任何規則。"); }
    }

    private static ObjectScaleRule? ConvertRule(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object || !Try(row, "Type", out var type) ||
            !Try(row, "Value", out var value) || !Try(row, "Scale", out var scaleValue) ||
            !Try(row, "Enabled", out var enabledValue) ||
            enabledValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
        int id = -1;
        if (type.ValueKind == JsonValueKind.Number) { if (!type.TryGetInt32(out id)) return null; }
        else if (type.ValueKind == JsonValueKind.String)
        {
            string name = type.GetString() ?? "";
            id = name.ToLowerInvariant() switch
            { "name" => 0, "modelcharaid" => 1, "modelskeletonid" => 2, "dataid" => 3, "objectid" => 4, _ => -1 };
            if (id == -1 && !int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return null;
        }
        ObjectScaleMatch? match = id switch
        { 0 => ObjectScaleMatch.Name, 1 => ObjectScaleMatch.ModelCharaId, 2 => ObjectScaleMatch.ModelSkeletonId,
          3 => ObjectScaleMatch.DataId, 4 => ObjectScaleMatch.ObjectId, _ => null };
        if (match is null) return null; // ObjectKind rules are not supported by the character-only renderer.
        float scale;
        if (scaleValue.ValueKind == JsonValueKind.Number)
        { if (!scaleValue.TryGetSingle(out scale)) return null; }
        else if (scaleValue.ValueKind == JsonValueKind.String &&
            float.TryParse(scaleValue.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out scale)) { }
        else return null;
        if (!float.IsFinite(scale) || scale < .05f || scale > 5) return null; // Do not silently change a DR multiplier.
        string? identifier = value.ValueKind == JsonValueKind.String ? value.GetString() :
            value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var number) ? number.ToString(CultureInfo.InvariantCulture) : null;
        if (identifier is null) return null;
        var rule = new ObjectScaleRule { Match = match.Value, Value = identifier, Scale = scale,
            Enabled = true, FollowNameplate = true, NameplateOffsetY = 0 };
        if (Try(row, "Note", out var note) && note.ValueKind == JsonValueKind.String) rule.Note = note.GetString() ?? "";
        if (Try(row, "ScaleVFX", out var vfx) && vfx.ValueKind is JsonValueKind.True or JsonValueKind.False)
            rule.ScaleVfx = vfx.GetBoolean();
        if (CompiledScaleRule.Compile(rule) is null) return null;
        rule.Enabled = enabledValue.GetBoolean();
        return rule;
    }

    private static bool Try(JsonElement obj, string key, out JsonElement value)
    {
        value = default;
        if (obj.ValueKind != JsonValueKind.Object) return false;
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; }
        return false;
    }

    private static string Key(ObjectScaleRule r)
    {
        var compiled = CompiledScaleRule.Compile(new ObjectScaleRule
        { Enabled = true, Match = r.Match, Value = r.Value, Scale = r.Scale });
        return ((int)r.Match).ToString(CultureInfo.InvariantCulture) + ":" +
            (r.Match == ObjectScaleMatch.Name ? r.Value.Trim() : compiled?.Number.ToString(CultureInfo.InvariantCulture) ?? r.Value.Trim());
    }

    internal static ObjectScaleRule Copy(ObjectScaleRule r) => new()
    {
        Enabled = r.Enabled, Note = r.Note, Match = r.Match, Value = r.Value, Scale = r.Scale,
        ScaleVfx = r.ScaleVfx, FollowNameplate = r.FollowNameplate, NameplateOffsetY = r.NameplateOffsetY
    };

    internal static List<ObjectScaleRule> Merge(IReadOnlyList<ObjectScaleRule> current,
        IReadOnlyList<ObjectScaleRule> incoming, bool replace)
    {
        var result = replace ? new List<ObjectScaleRule>() : current.Select(Copy).ToList();
        var keys = result.Select(Key).ToHashSet(StringComparer.Ordinal);
        foreach (var rule in incoming)
            if (result.Count < 256 && keys.Add(Key(rule))) result.Add(Copy(rule));
        return result;
    }

    internal static DrScaleImportResult ReadFromDirectory(string? drDirectory)
    {
        if (drDirectory is null || !Directory.Exists(drDirectory))
            return new([], 0, 0, "未找到 DR 設定，可從 DR 匯出文字匯入。", false);
        try
        {
            var root = Path.GetFullPath(drDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if ((File.GetAttributes(drDirectory) & FileAttributes.ReparsePoint) != 0) return Error("DR 設定目錄無法安全辨識。");
            var candidates = new List<(string Path, int Priority, DateTime Updated)>();
            var queue = new Queue<(string Path, int Depth)>();
            queue.Enqueue((drDirectory, 0));
            int visited = 0;
            while (queue.Count != 0 && visited++ < 128)
            {
                var (folder, depth) = queue.Dequeue();
                foreach (var path in Directory.EnumerateFiles(folder, "*.json").Take(4096))
                {
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) continue;
                    string filename = Path.GetFileNameWithoutExtension(path);
                    string parent = Path.GetFileName(Path.GetDirectoryName(path)) ?? "";
                    int priority = Array.FindIndex(ModuleNames, n => string.Equals(n, filename, StringComparison.OrdinalIgnoreCase));
                    if (priority < 0 && filename is "Config" or "Configuration")
                        priority = Array.FindIndex(ModuleNames, n => string.Equals(n, parent, StringComparison.OrdinalIgnoreCase));
                    if (priority >= 0) candidates.Add((path, priority, File.GetLastWriteTimeUtc(path)));
                }
                if (depth >= 4) continue;
                foreach (var dir in Directory.EnumerateDirectories(folder).Take(128))
                {
                    var info = new DirectoryInfo(dir);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        !Path.GetFullPath(dir).StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
                        new[] { "backup", "backups", "cache", "dev", "temp", "logs" }.Contains(info.Name, StringComparer.OrdinalIgnoreCase)) continue;
                    queue.Enqueue((dir, depth + 1));
                }
            }
            var chosen = candidates.OrderBy(x => x.Priority).ThenByDescending(x => x.Updated).FirstOrDefault();
            if (chosen.Path is null) return new([], 0, 0, "未找到 DR 縮放設定，可從 DR 匯出文字匯入。", false);
            using var stream = new FileStream(chosen.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxBytes) return Error("DR 縮放設定過大，未匯入。");
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            return Parse(Utf8.GetString(bytes));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or DecoderFallbackException)
        { return Error("DR 縮放設定暫時無法讀取，未修改目前規則；可稍後重新讀取。"); }
    }

    internal static bool TryAutomatic(ObjectScaleSettings settings, string? drDirectory)
    {
        if (settings.DrImportComplete) return false;
        if (settings.Rules.Count != 0)
        {
            settings.DrImportComplete = true;
            settings.DrImportMessage = "目前已有 Object Scale 規則，未自動覆寫；可讀取 DR 設定預覽後匯入。";
            return true;
        }
        var preview = ReadFromDirectory(drDirectory);
        settings.DrImportMessage = preview.Message;
        if (!preview.CanImport) return false;
        settings.Rules = Merge([], preview.Rules, true);
        settings.DrImportComplete = true;
        settings.DrImportMessage = $"已自動匯入 DR 的 {settings.Rules.Count} 筆大小規則。" +
            (preview.Skipped == 0 ? "" : $" 略過 {preview.Skipped} 筆規則。") + " 半徑不匯入；功能開關維持原狀。";
        settings.Normalize();
        return true;
    }

    private static DrScaleImportResult Error(string message) => new([], 0, 0, message, true);
}
