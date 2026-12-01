using System.Numerics;
using System.Text.Json;
using WayneComboTimer;

internal static class NativeHighlightChecks
{
    internal static void Run(string? path)
    {
        if (path is null) throw new Exception("Live-highlight regression checks require the pinned Global action metadata.");
        int checks = 0;
        void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
        var rows = JsonSerializer.Deserialize<ComboActionData[]>(File.ReadAllText(path))!;
        var catalog = new ComboHintCatalog(rows);
        uint[] output = new uint[8];
        void Expect(uint job, uint last, byte level, uint[] lit, uint[] wanted,
            bool active = true, bool area = false, ComboHighlightState state = ComboHighlightState.None,
            Func<uint, uint>? adjusted = null)
        {
            var lights = lit.ToHashSet();
            int count = catalog.FillLive(last, active, job, level, area, state, output,
                adjusted ?? (static id => id), lights.Contains);
            Check(output.Take(count).Order().SequenceEqual(wanted.Order()),
                $"Live highlights: job {job}, last {last}, level {level}; expected [{string.Join(',', wanted)}], got [{string.Join(',', output.Take(count))}]");
            Check(output.Take(count).All(lights.Contains), "No unlit potential branch can be presented as a live suggestion");
        }

        // Every supported job gets one-lit, multiple-lit and no-lit cases using actual Global metadata.
        var cases = new (uint Job, uint Last, uint[] Lit)[]
        {
            (19, 9, [15]), (21, 37, [42,45]), (32, 3623, [3632]),
            (37, 16139, [16145]), (22, 16479, [36954,36955]),
            (30, 2242, [2255,3563]), (34, 36963, [7478,7479,7480]),
            (39, 24374, [24375]), (31, 7411, [7412]),
            (38, 15989, [15991]), (35, 7527, [7528]),
            (41, 0, [34606]), (43, 44879, [44883])
        };
        foreach (var test in cases)
        {
            var state = test.Job == 41 ? ComboHighlightState.HonedSteel : ComboHighlightState.None;
            Expect(test.Job, test.Last, 100, test.Lit, test.Lit, state: state);
            Expect(test.Job, test.Last, 100, [test.Lit[0]], [test.Lit[0]], state: state);
            Expect(test.Job, test.Last, 100, [], [], state: state);
        }
        // The screenshot regressions.
        Expect(38, 15989, 100, [15990,15991], [15991]);
        Expect(38, 15989, 100, [15990,15991,15992], [15991,15992]);
        Expect(38, 15990, 100, [15992], [15992], active: false);
        Expect(38, 15993, 100, [15994,15995], [15995], area: true);
        Expect(38, 15994, 100, [15995,15996], [15995,15996], active: false, area: true);
        Expect(38, 15989, 19, [15990,15991], [15990]);
        Expect(38, 15989, 100, [15991,15992], [], state: ComboHighlightState.Dancing);
        Expect(41, 0, 100, [34606,34607], [34606], active: false, state: ComboHighlightState.HonedSteel);
        Expect(41, 0, 100, [34606,34607], [34607], active: false, state: ComboHighlightState.HonedReavers);
        Expect(41, 0, 100, [34614,34615], [34614], active: false, area: true, state: ComboHighlightState.HonedSteel);
        Expect(41, 0, 100, [34614,34615], [34615], active: false, area: true, state: ComboHighlightState.HonedReavers);
        Expect(41, 34606, 100, [34608], [34608]);
        Expect(41, 34606, 100, [34609], [34609]);
        Expect(41, 34606, 100, [34608,34609], [34608,34609]);
        Expect(41, 34608, 100, [34611], [34611]);
        Expect(41, 34609, 100, [34612], [34612]);
        Expect(41, 34617, 100, [34619], [34619], area: true);
        Expect(41, 0, 100, [34606], [], state: ComboHighlightState.Reawakened);
        Expect(41, 34606, 19, [34609], []); // Low-level sync cannot display an unlearned branch.

        // Ready-state continuations must remain visible after the normal combo timer has ended.
        foreach (uint id in new uint[] {16460,36918,36919,25748,25749,25750})
            Expect(19, 0, 100, [id], [id], active: false);
        foreach (uint id in new uint[] {16147,16150,36937,36938,36939})
            Expect(37, 0, 100, [id], [id], active: false);
        foreach (uint id in new uint[] {7525,7526,16530,25858,37002,37003})
            Expect(35, 0, 100, [id], [id], active: false);
        foreach (uint id in new uint[] {24382,24383,36970,36971,24395,24396})
            Expect(39, 0, 100, [id], [id], active: false);
        Expect(35, 0, 100, [7525,7526], [7525,7526], active: false);
        Expect(19, 0, 75, [16460,36918], [], active: false);
        Expect(37, 0, 99, [36937,36938,36939], [], active: false);
        Expect(31, 0, 67, [36978], [], active: false);
        Expect(31, 0, 68, [36978], [36978], active: false);
        Expect(31, 0, 100, [36978], [36978], active: false);
        Expect(31, 0, 100, [7410], [], active: false); // Obsolete Heat Blast is upgraded, not shown beside Blazing Shot.
        Expect(21, 0, 100, [49], [], active: false);
        Expect(21, 0, 100, [3549], [3549], active: false);
        Expect(1, 9, 4, [15], [15]);
        Expect(3, 31, 4, [37], [37]);
        Expect(4, 75, 18, [78,87], [78,87]);
        Expect(29, 2240, 4, [2242], [2242]);
        Expect(20, 0, 100, [53], []);
        Expect(22, 75, 100, [36954,36955], [36954,36955], adjusted: _ => 88);

        Func<uint, uint> identity = static id => id;
        Func<uint, bool> lights = static id => id is 36954 or 36955 or 34606;
        for (int i = 0; i < 200; i++)
        { catalog.FillLive(75,true,22,100,false,0,output,identity,lights); catalog.FillLive(0,false,41,100,false,ComboHighlightState.HonedSteel,output,identity,lights); }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        { catalog.FillLive(75,true,22,100,false,0,output,identity,lights); catalog.FillLive(0,false,41,100,false,ComboHighlightState.HonedSteel,output,identity,lights); }
        Check(GC.GetAllocatedBytesForCurrentThread() == allocated, "Live selection allocates no steady-state per-frame objects");
        Console.WriteLine($"Passed {checks} live-highlight checks across all 13 supported jobs, base classes, procs, upgrades, level sync and expired basic timers.");
    }
}
