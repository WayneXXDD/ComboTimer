using System.Numerics;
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
    }
}
