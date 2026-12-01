using WayneComboTimer;
using Microsoft.VisualBasic.FileIO;

internal static class ReplacementMetadataChecks
{
    internal static void Run(string? path, string? traitPath)
    {
        if (path is null) throw new Exception("Replacement checks require the pinned Global ReplaceAction CSV.");
        if (traitPath is null) throw new Exception("Trait metadata path is required.");
        var levels = new Dictionary<uint, byte>();
        using (var parser = new TextFieldParser(traitPath))
        {
            parser.SetDelimiters(","); parser.HasFieldsEnclosedInQuotes = true;
            var head = parser.ReadFields()!;
            int key = Array.IndexOf(head, "#"), level = Array.IndexOf(head, "Level");
            while (!parser.EndOfData)
            {
                var row = parser.ReadFields()!;
                levels[uint.Parse(row[key])] = byte.Parse(row[level]);
            }
        }
        var expectedLevels = new Dictionary<uint, byte>();
        var lines = File.ReadAllLines(path);
        var headers = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(headers, name);
        int checks = 0;
        foreach (var line in lines.Skip(1))
        {
            var values = line.Split(',');
            if (values.Length != headers.Length || !uint.TryParse(values[Column("Action")], out var root) || root == 0) continue;
            for (int i = 0; i < 4; i++)
            {
                uint child = uint.Parse(values[Column("ReplaceActions[" + i + "]")]);
                if (child == 0) continue;
                checks++;
                if (!ActionReplacementRules.Related(root, child)) throw new Exception($"Missing replacement relationship {root} -> {child}");
                if (values[Column("Type" + (i + 1))] == "3")
                {
                    checks++;
                    uint trait = uint.Parse(values[Column("Param" + (i + 1))]);
                    byte level = levels[trait];
                    expectedLevels[child] = expectedLevels.TryGetValue(child, out var existing) ? Math.Min(existing, level) : level;
                    if (!ActionReplacementRules.Permanent(root).Contains(child))
                        throw new Exception($"Missing learned trait replacement {root} -> {child}");
                }
            }
        }
        foreach (var pair in expectedLevels)
        {
            checks++;
            if (ActionReplacementRules.MinimumLevel(pair.Key) != pair.Value)
                throw new Exception($"Incorrect trait unlock level for {pair.Key}.");
        }
        if (checks < 500) throw new Exception("The pinned replacement metadata was unexpectedly incomplete.");
        Console.WriteLine($"Passed {checks} actual Global replacement-family and learned-upgrade metadata checks.");
    }
}
