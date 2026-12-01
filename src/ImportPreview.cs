using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WayneComboTimer;

internal sealed record ImportChange(int Module, string Path, string Before, string After);
internal sealed record ImportResult(int Module, string Message, Exception? Error = null);

internal sealed class ImportPreview
{
    internal static readonly string[][] ModuleKeys =
    [
        ["AlwaysVisible", "NoComboText", "FontSize", "OffsetX", "OffsetY", "Color", "EdgeColor",
         "LeadingZero", "DecimalPlaces", "UseScreenText", "ComboVisual"],
        ["EnemyHp"], ["EnemyDebuffs"], ["Distance"], ["PersonalDebuffs"], ["Fps"], ["Ping"]
    ];
    private static readonly string[] FileNames =
        ["SimpleTweaksPlugin/UiAdjustments@ComboTimer", "EnmityHp", "EnemyListDebuffs",
         "Distance", "BigPlayerDebuffs", "FPSPlugin", "PingPlugin"];
    private static readonly string[] LegacyHp =
        ["IsLeftAligned", "OffsetX", "OffsetY", "Size", "Color", "BGColor", "FrameBorder",
         "FrameBorderColor", "PaddingX", "PaddingY"];

    internal string Before { get; }
    internal string After { get; }
    internal IReadOnlyList<int> Modules { get; }
    internal IReadOnlyList<ImportChange> Changes { get; }
    internal IReadOnlyList<ImportResult> Results { get; }
    internal bool HasChanges => Changes.Count != 0;

    private ImportPreview(string before, string after, List<int> modules,
        List<ImportChange> changes, List<ImportResult> results)
        => (Before, After, Modules, Changes, Results) = (before, after, modules, changes, results);

    internal static ImportPreview Create(string current, string directory, IEnumerable<int> selected)
    {
        var before = SettingsImport.Object(current);
        var candidate = (JsonObject)before.DeepClone();
        var modules = new List<int>();
        var changes = new List<ImportChange>();
        var results = new List<ImportResult>();
        foreach (int module in selected.Distinct().Order())
        {
            if (module is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(selected));
            var file = Path.Combine(directory, FileNames[module].Replace('/', Path.DirectorySeparatorChar) + ".json");
            if (!File.Exists(file)) { results.Add(new(module, "沒有找到原設定檔；目前設定不變。")); continue; }
            try
            {
                var json = File.ReadAllText(file);
                var normalized = SettingsImport.Object(json);
                switch (module)
                {
                    case 0:
                        // Preserve newer visual options that SimpleTweaks does not know about.
                        foreach (var key in ModuleKeys[0].Where(k => k != "ComboVisual"))
                            if (normalized.TryGetPropertyValue(key, out var comboValue)) candidate[key] = comboValue?.DeepClone();
                        break;
                    case 1:
                        var hp = ToNode(SettingsImport.Read<EnemyHpSettings>(json));
                        var existingHp = candidate["EnemyHp"]?.DeepClone() as JsonObject ?? ToNode(new EnemyHpSettings());
                        foreach (var key in LegacyHp) existingHp[key] = hp[key]?.DeepClone();
                        candidate["EnemyHp"] = existingHp;
                        break;
                    case 2:
                        var debuffs = SettingsImport.Read<EnemyDebuffSettings>(json);
                        debuffs.Enabled = Enabled(before, 2);
                        candidate["EnemyDebuffs"] = ToNode(debuffs);
                        break;
                    case 3:
                        var distance = SettingsImport.Read<DistanceSettings>(json);
                        if (distance.DistanceWidgetConfigs is null || distance.DistanceWidgetConfigs.Any(w => w is null))
                            throw new JsonException("Invalid distance widgets.");
                        foreach (var widget in distance.DistanceWidgetConfigs)
                        {
                            widget.Filters ??= new();
                            DisplayRules.SetDistanceMode(widget, DisplayRules.DistanceMode(widget));
                        }
                        candidate["Distance"] = ToNode(distance);
                        break;
                    case 4:
                        if (normalized["bScale"] is not JsonValue scaleValue || !scaleValue.TryGetValue<float>(out var scale) ||
                            !float.IsFinite(scale) || scale is < .5f or > 4)
                            throw new JsonException("Invalid personal status scale.");
                        candidate["PersonalDebuffs"] = ToNode(new PersonalDebuffSettings { Scale = scale });
                        break;
                    case 5:
                        var fps = SettingsImport.Read<FpsSettings>(json);
                        fps.Enable = Enabled(before, 5);
                        candidate["Fps"] = ToNode(fps);
                        break;
                    case 6:
                        var ping = SettingsImport.Read<PingSettings>(json);
                        var currentPing = before["Ping"]?.Deserialize<PingSettings>(SettingsImport.JsonOptions);
                        if (currentPing is not null) ping.MonitorWaitingFontColor = currentPing.MonitorWaitingFontColor;
                        var iniPath = Path.Combine(Directory.GetParent(directory)?.FullName ?? directory, "dalamudUI.ini");
                        if (File.Exists(iniPath)) SettingsImport.ImportPingWindowPositions(ping, File.ReadAllText(iniPath));
                        if (ping.TrackingMode == 3) ping.TrackingMode = 0;
                        candidate["Ping"] = ToNode(ping);
                        break;
                }
                modules.Add(module);
                foreach (var key in ModuleKeys[module])
                    Diff(module, key, before[key], candidate[key], changes);
                results.Add(new(module, "已讀取預覽；尚未套用。"));
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                // Restore this module's candidate only; another valid selected file can still be imported.
                foreach (var key in ModuleKeys[module]) candidate[key] = before[key]?.DeepClone();
                results.Add(new(module, "讀取失敗；目前設定不變。", e));
            }
        }
        return new(current, candidate.ToJsonString(SettingsImport.JsonOptions), modules, changes, results);
    }

    internal static string MergeModules(string current, string snapshot, IEnumerable<int> modules)
    {
        var result = SettingsImport.Object(current);
        var source = SettingsImport.Object(snapshot);
        foreach (int module in modules.Distinct())
        {
            if (module is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(modules));
            foreach (var key in ModuleKeys[module]) result[key] = source[key]?.DeepClone();
        }
        // Module toggles and unselected settings always come from the current configuration.
        return result.ToJsonString(SettingsImport.JsonOptions);
    }

    private static JsonObject ToNode<T>(T value)
        => (JsonObject)JsonSerializer.SerializeToNode(value, SettingsImport.JsonOptions)!;
    private static bool Enabled(JsonObject root, int index)
        => root["Modules"] is JsonArray values && values.Count > index && values[index]?.GetValue<bool>() == true;

    private static void Diff(int module, string path, JsonNode? before, JsonNode? after, List<ImportChange> result)
    {
        if (JsonNode.DeepEquals(before, after)) return;
        if (before is JsonObject a && after is JsonObject b)
        {
            foreach (var key in a.Select(p => p.Key).Union(b.Select(p => p.Key)))
                Diff(module, path + "." + key, a[key], b[key], result);
            return;
        }
        if (before is JsonArray x && after is JsonArray y && x.Count == y.Count)
        {
            for (int i = 0; i < x.Count; i++) Diff(module, path + "[" + (i + 1) + "]", x[i], y[i], result);
            return;
        }
        result.Add(new(module, Friendly(path), Show(path, before), Show(path, after)));
    }

    private static string Show(string path, JsonNode? value)
    {
        if (value is null) return "未自訂";
        if (value is JsonValue v && v.TryGetValue<bool>(out var boolean)) return boolean ? "開啟" : "關閉";
        if (value is JsonValue number && number.TryGetValue<int>(out var index))
        {
            string[]? choices = path switch
            {
                "EnemyHp.DisplayMode" => ["百分比", "目前HP", "目前／最大HP", "百分比＋目前HP"],
                "Ping.DisplayMode" => ["完整浮窗", "精簡浮窗", "微型浮窗", "DTR"],
                "Ping.TrackingMode" => ["自動", "ICMP", "Windows API"],
                _ when path.EndsWith(".ColorMode") => ["固定顏色", "沿用目標欄顏色", "依距離變色"],
                _ => null
            };
            if (choices is not null && index >= 0 && index < choices.Length) return choices[index];
        }
        var text = value.ToJsonString();
        return text.Length > 180 ? text[..177] + "…" : text;
    }

    private static string Friendly(string path)
    {
        var labels = new Dictionary<string, string>
        {
            ["EnemyHp"] = "血量", ["EnemyDebuffs"] = "敵人減益", ["PersonalDebuffs"] = "個人減益",
            ["DistanceWidgetConfigs"] = "距離項目", ["MonitorPosition"] = "浮窗位置",
            ["GraphPosition"] = "歷史圖位置", ["TextPosition"] = "文字位置",
            ["OffsetX"] = "X偏移", ["OffsetY"] = "Y偏移", ["FontSize"] = "字體大小",
            ["FontScale"] = "字體大小", ["GroupX"] = "群組X位置", ["GroupY"] = "群組Y位置",
            ["Size"] = "大小", ["Scale"] = "縮放", ["Color"] = "顏色",
            ["TextColor"] = "文字顏色", ["MonitorFontColor"] = "Ping文字顏色",
            ["DurationTextColor"] = "倒數顏色", ["DisplayMode"] = "顯示模式",
        };
        foreach (var label in labels.OrderByDescending(p => p.Key.Length))
            path = path.Replace(label.Key, label.Value, StringComparison.Ordinal);
        return path;
    }
}
