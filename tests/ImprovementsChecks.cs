using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayneComboTimer;

internal static class ImprovementsChecks
{
    internal static async Task Run()
    {
        int checks = 0;
        void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
        var widget = new DistanceWidget { TrackTargetBarTextColor = true, UseDistanceBasedColor = true };
        Check(DisplayRules.DistanceMode(widget) == DistanceColorMode.TargetBar, "Legacy combined flags preserve the formerly effective color");
        DisplayRules.SetDistanceMode(widget, DistanceColorMode.Distance);
        Check(!widget.TrackTargetBarTextColor && widget.UseDistanceBasedColor, "Distance colors cannot be overwritten by target tracking");
        Check(DisplayRules.DistanceMode(widget) == DistanceColorMode.Distance, "Explicit distance mode");
        DisplayRules.SetDistanceMode(widget, DistanceColorMode.Fixed);
        Check(!widget.TrackTargetBarTextColor && !widget.UseDistanceBasedColor, "Fixed color mode clears conflicting flags");

        var normal = new Vector4(.3f, .4f, .5f, 1);
        var visual = new ComboVisualSettings();
        Check(!visual.WarningEnabled && !visual.ProgressBarEnabled, "Upgrading retains the old timer appearance");
        Check(DisplayRules.ComboColor(normal, visual, 1) == normal, "Disabled warnings keep configured colors");
        visual.WarningEnabled = true;
        Check(DisplayRules.ComboColor(normal, visual, 11) == normal, "Normal timer color");
        Check(DisplayRules.ComboColor(normal, visual, 10) == visual.WarningColor, "Warning threshold is inclusive");
        Check(DisplayRules.ComboColor(normal, visual, 5) == visual.CriticalColor, "Critical threshold takes precedence");
        Check(DisplayRules.ComboColor(normal, visual, null) == normal, "No timer does not show an alert");
        Check(DisplayRules.ComboColor(normal, visual, float.NaN) == normal, "Non-finite timer values do not show an alert");
        var progress = new ComboProgress();
        Check(progress.Fraction(60, true, 1) == 1, "Viper full duration");
        Check(progress.Fraction(30, true, 1) == .5f, "Viper half duration");
        Check(progress.Fraction(90, true, 1) == 1, "Durations above 60 remain valid");
        Check(progress.Fraction(45, true, 1) == .5f, "Extended duration progress");
        progress.Fraction(2, true, 1);
        Check(progress.Fraction(60, true, 1) == 1, "A refreshed Honed status starts a fresh progress window");
        Check(progress.Fraction(15, false, 2) == .5f, "Job/actor changes reset the window");
        Check(progress.Fraction(0, false, 2) == 0, "Expired timer clears progress");
        Check(progress.Fraction(float.PositiveInfinity, true, 1) == 0, "Invalid progress is hidden");

        var hp = new EnemyHpSettings();
        Check(hp.DecimalPlaces == 0 && hp.DisplayMode == HpDisplayMode.Percentage && !hp.LowHpEnabled,
            "Existing HP appearance remains the default");
        double percent = DisplayRules.HpPercent(9347, 10000)!.Value;
        Check(DisplayRules.HpLabel(percent, 9347, 10000, hp) == "93%", "Integer HP formatting");
        hp.DecimalPlaces = 1;
        Check(DisplayRules.HpLabel(percent, 9347, 10000, hp) == "93.5%", "One-decimal HP formatting");
        hp.DecimalPlaces = 2;
        Check(DisplayRules.HpLabel(percent, 9347, 10000, hp) == "93.47%", "Two-decimal HP formatting");
        Check(DisplayRules.HpPercent(uint.MaxValue, uint.MaxValue) == 100, "HP multiplication cannot overflow");
        Check(DisplayRules.HpPercent(100, 0) is null, "Unknown maximum HP is not divided by zero");
        Check(DisplayRules.HpPercent(200, 100) == 100, "Out-of-range HP is bounded");
        hp.UseActualHp = false;
        Check(!DisplayRules.NeedsActualHp(hp), "Native-bar percentage mode can avoid HP lookups");
        hp.DisplayMode = HpDisplayMode.CurrentAndMaximum;
        Check(DisplayRules.NeedsActualHp(hp), "HP number modes still acquire actual HP when percentage source is the native bar");
        Check(DisplayRules.HpLabel(percent, 9347, 10000, hp) == "9,347 / 10,000", "Actual HP formatting");
        hp.DisplayMode = HpDisplayMode.PercentageAndCurrent;
        Check(DisplayRules.HpLabel(percent, 9347, 10000, hp) == "93.47% (9,347)", "Combined HP formatting");

        foreach (float scale in new[] { .5f, 1f, 1.4f, 4f })
        foreach (int own in new[] { 0, 1, 3, 15 })
        for (int i = 0; i < 15; i++)
        {
            var geometry = PersonalDebuffLayout.FirstRow(i, own, scale);
            Check(geometry.X == i * 25 + Math.Min(i, own) * (int)((scale - 1) * 25) &&
                geometry.Scale == (i < own ? scale : 1) &&
                geometry.Y == (i < own ? -(int)(41 * (scale - 1) / 4.5f) : 0),
                "Original BigPlayerDebuffs geometry is preserved");
        }

        int starts = 0;
        var blockedCall = new TaskCompletionSource<double?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var backend = new BoundedMeasurement();
        Check(await backend.Run(() => { starts++; return blockedCall.Task; }, TimeSpan.FromMilliseconds(25),
            CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)) is null, "A blocked OS backend has a deadline");
        for (int i = 0; i < 8; i++)
            Check(await backend.Run(() => { starts++; return Task.FromResult<double?>(99); },
                TimeSpan.FromMilliseconds(25), CancellationToken.None) is null, "No duplicate call is queued while the original is pending");
        Check(starts == 1, "Repeated timeouts do not build an unbounded worker backlog");
        blockedCall.SetResult(77);
        Check(await backend.Run(() => Task.FromResult<double?>(42), TimeSpan.FromSeconds(1), CancellationToken.None) == 42,
            "The backend recovers after a stale call finishes");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            bool propagated = false;
            try { await backend.Run(() => Task.FromResult<double?>(1), TimeSpan.FromSeconds(1), cancelled.Token); }
            catch (OperationCanceledException) { propagated = true; }
            Check(propagated, "Bounded measurements propagate unload cancellation");
        }
        var good = new BoundedMeasurement();
        var bad = new BoundedMeasurement();
        var never = new TaskCompletionSource<double?>();
        var values = await Task.WhenAll(
            good.Run(() => Task.FromResult<double?>(48), TimeSpan.FromMilliseconds(25), CancellationToken.None),
            bad.Run(() => never.Task, TimeSpan.FromMilliseconds(25), CancellationToken.None));
        Check(PingMonitor.Choose(values[0], values[1]) == 48, "A stalled backend cannot discard the healthy measurement");
        never.SetResult(null);

        double time = 0; int failures = 0, cleaned = 0, healthy = 0;
        var guard = new ModuleExecutionGuard((_, _) => failures++, () => time);
        Check(!guard.Run(2, () => throw new Exception(), () => cleaned++), "Failed module is isolated");
        Check(guard.Run(3, () => healthy++), "Another module still runs");
        Check(!guard.Run(2, () => throw new Exception()), "A failed module waits before retrying");
        Check(failures == 1 && cleaned == 1 && healthy == 1, "Failures are cleaned up and not logged every frame");
        time = 11;
        Check(guard.Run(2, () => { }) && !guard.Failed(2), "A module can recover");
        for (int i = 0; i < 100; i++) { guard.CanRun(0); guard.Clear(0); }
        var allocations = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) { guard.CanRun(0); guard.Clear(0); }
        Check(GC.GetAllocatedBytesForCurrentThread() == allocations, "The healthy hot-path guard allocates no per-frame objects");
        Console.WriteLine($"Passed {checks} display, HP precision, bounded-network, layout and isolation checks.");

        HpAndWindowRegressionChecks.Run();
        await ImportChecks();
    }

    private static Task ImportChecks()
    {
        int checks = 0;
        void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
        var folder = Path.Combine(Path.GetTempPath(), "wayne-combo-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var current = new JsonObject
            {
                ["Modules"] = new JsonArray(true, false, true, true, true, true, true),
                ["FontSize"] = 22, ["OffsetX"] = -57,
                ["ComboVisual"] = JsonSerializer.SerializeToNode(new ComboVisualSettings { WarningEnabled = true }, SettingsImport.JsonOptions),
                ["EnemyHp"] = JsonSerializer.SerializeToNode(new EnemyHpSettings { OffsetX = 17, OffsetY = 19,
                    Size = 1.25f, DecimalPlaces = 2, DisplayMode = HpDisplayMode.PercentageAndCurrent }, SettingsImport.JsonOptions),
                ["EnemyDebuffs"] = JsonSerializer.SerializeToNode(new EnemyDebuffSettings(), SettingsImport.JsonOptions),
                ["Distance"] = JsonSerializer.SerializeToNode(new DistanceSettings(), SettingsImport.JsonOptions),
                ["PersonalDebuffs"] = JsonSerializer.SerializeToNode(new PersonalDebuffSettings { Scale = 1.7f }, SettingsImport.JsonOptions),
                ["Fps"] = JsonSerializer.SerializeToNode(new FpsSettings { HistorySnapshotCount = 123 }, SettingsImport.JsonOptions),
                ["Ping"] = JsonSerializer.SerializeToNode(new PingSettings { FontScale = 23, MonitorPosition = new(456, 789) }, SettingsImport.JsonOptions),
            };
            var original = """{"$type":"EnmityHp.Config, EnmityHp","OffsetX":-90,"OffsetY":-4,"Size":1.2,"Color":{"X":0.2,"Y":0.3,"Z":0.4,"W":1}}""";
            var source = Path.Combine(folder, "EnmityHp.json");
            File.WriteAllText(source, original);
            var before = current.ToJsonString();
            var plan = ImportPreview.Create(before, folder, new[] { 1, 3 });
            Check(plan.Modules.SequenceEqual(new[] { 1 }), "A missing selected source does not reset another module");
            Check(plan.HasChanges && plan.Changes.All(c => c.Module == 1), "Only selected valid modules produce changes");
            var after = SettingsImport.Object(plan.After);
            Check(after["EnemyHp"]!["OffsetX"]!.GetValue<int>() == -90, "Selected HP offset is imported");
            Check(after["EnemyHp"]!["DecimalPlaces"]!.GetValue<int>() == 2, "Reimporting an old source preserves the new precision setting");
            Check(after["EnemyHp"]!["DisplayMode"]!.GetValue<int>() == (int)HpDisplayMode.PercentageAndCurrent, "Reimport preserves new display options");
            Check(JsonNode.DeepEquals(after["Ping"], current["Ping"]) && JsonNode.DeepEquals(after["Fps"], current["Fps"]),
                "Unselected position, font and module settings are unchanged");
            Check(JsonNode.DeepEquals(after["Modules"], current["Modules"]), "Import does not silently enable or disable modules");
            Check(File.ReadAllText(source) == original, "Reading a preview never modifies the original file");
            File.WriteAllText(source, """{"OffsetX":9876}""");
            Check(SettingsImport.Object(plan.After)["EnemyHp"]!["OffsetX"]!.GetValue<int>() == -90,
                "Applying a preview uses the reviewed snapshot rather than rereading a changed source");
            after["Fps"]!["HistorySnapshotCount"] = 777;
            var restored = SettingsImport.Object(ImportPreview.MergeModules(after.ToJsonString(), plan.Before, plan.Modules));
            Check(JsonNode.DeepEquals(restored["EnemyHp"], current["EnemyHp"]), "Undo restores the imported module");
            Check(restored["Fps"]!["HistorySnapshotCount"]!.GetValue<int>() == 777, "Undo preserves subsequent changes to another module");

            File.WriteAllText(Path.Combine(folder, "FPSPlugin.json"), "{");
            var broken = ImportPreview.Create(before, folder, new[] { 5 });
            Check(broken.Modules.Count == 0 && broken.Results[0].Error is not null && !broken.HasChanges,
                "Malformed original settings cannot reset a module");
            File.WriteAllText(Path.Combine(folder, "BigPlayerDebuffs.json"), """{"bScale":2.1}""");
            var personal = ImportPreview.Create(before, folder, new[] { 4 });
            Check(SettingsImport.Object(personal.After)["PersonalDebuffs"]!["Scale"]!.GetValue<float>() == 2.1f,
                "Original personal status scale imports independently");
            Check(SettingsImport.Object(personal.After)["EnemyHp"]!.ToJsonString() == current["EnemyHp"]!.ToJsonString(),
                "Personal scale import preserves HP settings");
            Directory.CreateDirectory(Path.Combine(folder, "SimpleTweaksPlugin"));
            File.WriteAllText(Path.Combine(folder, "SimpleTweaksPlugin", "UiAdjustments@ComboTimer.json"),
                """{"FontSize":31,"OffsetX":44,"Color":{"X":1,"Y":0,"Z":1,"W":1}}""");
            var combo = ImportPreview.Create(before, folder, new[] { 0 });
            var comboAfter = SettingsImport.Object(combo.After);
            Check(comboAfter["FontSize"]!.GetValue<int>() == 31 && comboAfter["OffsetX"]!.GetValue<int>() == 44,
                "Original Combo Timer appearance imports independently");
            Check(JsonNode.DeepEquals(comboAfter["ComboVisual"], current["ComboVisual"]), "Original imports preserve new warning/progress settings");
            bool rejected = false;
            try { SettingsImport.Read<EnemyHpSettings>("null"); }
            catch (JsonException) { rejected = true; }
            Check(rejected, "Null files are rejected instead of becoming default settings");
        }
        finally
        {
            if (!Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Unexpected temporary path.");
            Directory.Delete(folder, true);
        }
        Console.WriteLine($"Passed {checks} selective import, immutable preview, exact-position and undo checks.");
        return Task.CompletedTask;
    }
}
