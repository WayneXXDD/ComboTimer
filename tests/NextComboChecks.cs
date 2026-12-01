using System.Numerics;
using System.Text.Json;
using WayneComboTimer;

internal static class NextComboChecks
{
    internal static void Run(string? path)
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        var settings = new NextComboSettings();
        Check(settings.Enabled, "The requested next-combo layout is enabled on upgrade");
        var old = new Vector2(300, 400);
        var one = ComboHintLayout.Calculate(old, settings, 1);
        var two = ComboHintLayout.Calculate(old, settings, 2);
        var three = ComboHintLayout.Calculate(old, settings, 3);
        Check(one.Timer == old, "The countdown defaults to its original Simple Tweaks position");
        Check(one.Timer == two.Timer && two.Timer == three.Timer, "Branch count cannot make the countdown jump");
        Check(one.Icon(0, 1) == two.Icon(1, 2), "A single branch stays close to the countdown");
        Check(two.Icon(0, 2).X == two.Icon(1, 2).X, "Two choices share one vertical column");
        Check(two.Icon(1, 2).Y - two.Icon(0, 2).Y == settings.IconSize + settings.IconGap,
            "Two choices have the configured vertical spacing");
        Check(three.Icon(2, 3) == two.Icon(1, 2) && three.Icon(0, 3).Y < two.Icon(0, 2).Y,
            "All three Samurai options fit upward without moving the timer");
        settings.Enabled = false;
        Check(ComboHintLayout.Calculate(old, settings, 2).Timer == two.Timer,
            "The icon toggle cannot move the countdown");
        settings.Enabled = true;
        settings.IconSize = float.NaN; settings.Offset = new(float.NaN, float.PositiveInfinity);
        Check(ComboHintLayout.Calculate(old, settings, 2) == two, "Invalid legacy values cannot push the new HUD off-screen");

        ComboPlacementChecks.Run();
        if (path is null) { Console.WriteLine($"Passed {checks} next-combo layout checks; no game-data path supplied."); return; }
        var rows = JsonSerializer.Deserialize<ComboActionData[]>(File.ReadAllText(path))!;
        var catalog = new ComboHintCatalog(rows);
        uint[] output = new uint[8];
        void Expect(uint job, uint last, byte level, uint[] wanted, Func<uint, uint>? adjust = null, bool active = true, bool area = false)
        {
            int count = catalog.Fill(last, active, job, level, area, output, adjust ?? (static id => id));
            var actual = output.Take(count).Order().ToArray();
            Check(actual.SequenceEqual(wanted.Order()),
                $"Job {job}, last {last}, level {level}: expected [{string.Join(',', wanted)}], got [{string.Join(',', actual)}]");
        }

        Expect(1, 9, 4, [15]);
        Expect(3, 31, 4, [37]);
        Expect(4, 75, 18, [78, 87]);
        Expect(29, 2240, 4, [2242]);
        Expect(19, 9, 100, [15]);
        Expect(19, 7381, 100, [16457]);
        Expect(21, 41, 100, [16462]);
        Expect(22, 86, 100, [7397]);
        Expect(22, 25770, 100, [7397]);
        Expect(22, 7397, 100, [16477]);
        Expect(30, 2254, 100, [16488]);
        Expect(32, 3621, 100, [16468]);
        Expect(37, 16141, 100, [16149]);
        Expect(38, 15993, 100, [15994]);
        Expect(39, 24376, 100, [24377]);
        Expect(19, 15, 59, [21]);
        Expect(19, 15, 60, [3539]);
        Expect(21, 37, 49, [42]);
        Expect(21, 37, 50, [42, 45]);
        Expect(22, 75, 17, [78]);
        Expect(22, 75, 18, [78, 87]);
        Expect(22, 16479, 100, [36954, 36955]);
        Expect(22, 36954, 100, [25771]);
        Expect(22, 36955, 100, [25772]);
        Expect(22, 25771, 100, [3554]);
        Expect(22, 25772, 100, [3556]);
        Expect(22, 3554, 63, []);
        Expect(22, 3554, 64, [36952]);
        Expect(22, 3556, 64, [36952]);
        Expect(30, 2242, 100, [2255, 3563]);
        Expect(31, 7411, 59, [2868]);
        Expect(31, 7411, 60, [7412]);
        Expect(31, 7412, 100, [7413]);
        Expect(32, 3623, 100, [3632]);
        Expect(34, 7477, 100, [7478, 7479, 7480]);
        Expect(34, 25780, 100, [7484, 7485]);
        Expect(34, 36963, 17, [7478]);
        Expect(35, 7527, 100, [7528], id => id == 7512 ? 7528u : id);
        Expect(35, 45961, 100, [7529], id => id == 7516 ? 7529u : id);
        Expect(35, 7525, 100, [16530]);
        Expect(35, 7526, 100, [16530]);
        Expect(35, 16530, 100, [25858]);
        Expect(37, 16139, 100, [16145]);
        Expect(38, 15989, 100, [15990]);
        Expect(39, 24374, 100, [24375]);
        Expect(43, 44879, 100, [44883]);
        Expect(43, 44883, 100, [44885]);
        Expect(41, 34606, 100, [34608, 34609]);
        Expect(41, 34607, 100, [34608, 34609]);
        Expect(41, 34606, 19, [34608]);
        Expect(41, 34608, 100, [34610, 34611]);
        Expect(41, 34609, 100, [34612, 34613]);
        Expect(41, 34614, 100, [34616, 34617]);
        Expect(41, 34617, 100, [34618, 34619], area: true);
        Expect(41, 0, 100, [34606, 34607], active: false);
        Expect(41, 0, 100, [34614, 34615], active: false, area: true);
        Expect(41, 0, 5, [34606], active: false);
        Expect(19, 9, 100, [], active: false);
        Expect(35, 9, 100, []); // No Paladin action can leak into a Red Mage HUD.
        Expect(22, 75, 100, [36954, 36955], _ => 88); // A hooked rotation cannot replace both branches.
        Expect(21, 37, 100, [42, 45], _ => 999999); // Invalid adjustment fails safely.

        foreach (uint job in new uint[] { 19, 21, 22, 30, 31, 32, 34, 35, 37, 38, 39, 41, 43 })
        {
            var links = rows.Where(a => !a.PvP && a.Level > 0 && a.Previous != 0 &&
                (a.Jobs & (1UL << (int)job)) != 0).ToArray();
            Check(links.Length > 0, $"Current game data has timed combo links for job {job}");
        }
        var sentinel = new ComboHintCatalog([
            new(100, 99, 0, 1UL << 19, 1),
            new(101, 99, 10, 1UL << 19, 1, true, true),
            new(102, 99, 10, 0, 1),
            new(103, 99, 10, 1UL << 19, 1, false, false)]);
        int valid = sentinel.Fill(99, true, 19, 100, false, output, static id => id);
        Check(valid == 1 && output[0] == 103, "Level-zero, PvP and unassigned NPC data are excluded; transformed player actions remain valid");
        Func<uint, uint> unchanged = static id => id;
        for (int i = 0; i < 100; i++) { catalog.Fill(75, true, 22, 100, false, output, unchanged); catalog.Fill(34606, true, 41, 100, false, output, unchanged); }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) { catalog.Fill(75, true, 22, 100, false, output, unchanged); catalog.Fill(34606, true, 41, 100, false, output, unchanged); }
        Check(GC.GetAllocatedBytesForCurrentThread() == allocated, "Steady-state standard and Viper selection allocate no per-frame objects");
        Console.WriteLine($"Passed {checks} next-combo branch, upgrade, job-filter, level-sync and fixed-countdown-position checks against Global game data.");
    }
}
