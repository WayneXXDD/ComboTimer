using WayneComboTimer;

internal static class ReplacementMetadataChecks
{
    internal static void Run(string? path)
    {
        if (path is null) throw new Exception("Replacement checks require the pinned Global ReplaceAction CSV.");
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
                    if (!ActionReplacementRules.Permanent(root).Contains(child))
                        throw new Exception($"Missing learned trait replacement {root} -> {child}");
                }
            }
        }
        if (checks < 500) throw new Exception("The pinned replacement metadata was unexpectedly incomplete.");
        Console.WriteLine($"Passed {checks} actual Global replacement-family and learned-upgrade metadata checks.");
    }
}
