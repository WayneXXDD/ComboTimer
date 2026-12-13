using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Plugin.Services;
using Dalamud.Plugin;
using Dalamud.Interface.ManagedFontAtlas;
using GameFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace WayneComboTimer;

internal sealed unsafe class StatisticsDisplay(IDtrBar dtr, IDalamudPluginInterface pi, Action<int> openSettings, Action changed) : IDisposable
{
    internal PingMonitor Monitor { get; } = new();
    private IFontHandle? pingFont;
    private float fontSize;
    private IDtrBarEntry? fpsEntry;
    private IDtrBarEntry? pingEntry;
    private readonly Queue<float> fpsHistory = new();
    private long lastFps;
    private Vector2 lastMonitorPosition = new(float.NaN);
    private Vector2 lastGraphPosition = new(float.NaN);
    private PingMonitor.Reading? dtrReading;
    private int dtrFormat = -1;
    private double[]? lastHistory;
    private float[] graphValues = [];
    private float graphMaximum = 100;
    private PingMonitor.Reading? textReading;
    private (int Mode, bool Minimal, bool HideAverage, bool Last, bool Average) textFormat;
    private string monitorText = "";

    internal void UpdateFps(bool active, FpsSettings fps)
    {
        if (!active)
        {
            fpsEntry?.Remove(); fpsEntry = null;
            fpsHistory.Clear(); lastFps = 0;
            return;
        }
        if (Stopwatch.GetElapsedTime(lastFps).TotalSeconds < 1) return;
        lastFps = Stopwatch.GetTimestamp();
        var framework = GameFramework.Instance();
        if (framework == null) return;
        float value = framework->FrameRate;
        if (float.IsFinite(value) && value > 0 && !framework->WindowInactive) fpsHistory.Enqueue(value);
        while (fpsHistory.Count > Math.Clamp(fps.HistorySnapshotCount, 1, 3600)) fpsHistory.Dequeue();
        try { fpsEntry ??= dtr.Get("FPS Display"); }
        catch (ArgumentException) { }
        if (fpsEntry == null) return;
        var format = fps.ShowDecimals ? "F2" : "F0";
        string text = value.ToString(format);
        if (!fps.NoLabels) text = fps.AlternativeFPSLabel ? text + "fps" : "FPS:" + text;
        (double average, float minimum) = FpsSummary.Calculate(fpsHistory,
            fps.ShowAverage || fps.DtrTooltip, fps.ShowMinimum || fps.DtrTooltip);
        if (fps.ShowAverage && fpsHistory.Count > 0) text += " / " + (fps.NoLabels ? "" : "Avg:") + average.ToString(format);
        if (fps.ShowMinimum && fpsHistory.Count > 0) text += " / " + (fps.NoLabels ? "" : "Min:") + minimum.ToString(format);
        fpsEntry.Text = text;
        fpsEntry.Shown = true;
        fpsEntry.Tooltip = fps.DtrTooltip && fpsHistory.Count > 0
            ? (Dalamud.Game.Text.SeStringHandling.SeString)$"Average: {average:F1}\nMinimum: {minimum:F1}" : null;
        fpsEntry.OnClick = fps.DtrOpenSettings ? _ => openSettings(5) : null;
    }

    internal void UpdatePing(bool active, PingSettings ping, uint dataCenterId)
    {
        Monitor.QueueSize = Math.Clamp(ping.PingQueueSize, 1, 300);
        Monitor.TrackingMode = ping.TrackingMode;
        Monitor.SetActive(active, dataCenterId);
        if (!active || ping.DisplayMode != 3)
        {
            pingEntry?.Remove(); pingEntry = null; dtrReading = null; dtrFormat = -1;
            return;
        }
        if (pingEntry == null)
        {
            try { pingEntry = dtr.Get("Ping0"); pingEntry.OnClick = _ => openSettings(6); }
            catch (ArgumentException) { }
        }
        if (pingEntry == null) return;
        var value = Monitor.Current;
        int format = (ping.ServerBarDisplayLast ? 1 : 0) | (ping.ServerBarDisplayAverage ? 2 : 0);
        if (!ReferenceEquals(dtrReading, value) || dtrFormat != format)
        {
            var pieces = new List<string>(2);
            if (ping.ServerBarDisplayLast) pieces.Add(value.Last.HasValue ? $"{value.Last:F0}ms" : "-- ms");
            if (ping.ServerBarDisplayAverage) pieces.Add(value.History.Length > 0 ? $"{value.Average:F0}ms" : "-- ms");
            pingEntry.Text = string.Join("/", pieces);
            pingEntry.Tooltip = value.State == PingMeasurementState.Waiting ? "Ping：等待第一筆測量…" :
                value.Error is null ? "Ping" : "Ping：" + value.Error;
            dtrReading = value; dtrFormat = format;
        }
        pingEntry.Shown = true;
    }

    internal void StopPing()
    {
        Monitor.SetActive(false, 0);
        pingEntry?.Remove(); pingEntry = null; dtrReading = null; dtrFormat = -1;
    }

    internal void Draw(bool active, bool cutscene, PingSettings settings)
    {
        if (!active || (cutscene && settings.HideOverlaysDuringCutscenes)) return;
        var reading = Monitor.Current;
        bool error = reading.State is PingMeasurementState.Timeout or PingMeasurementState.Failed;
        if (error && settings.HideErrors) return;
        var desiredFontSize = Math.Clamp(settings.FontScale, 8, 128);
        if (fontSize != desiredFontSize && !ImGui.IsAnyItemActive())
        {
            fontSize = desiredFontSize;
            pingFont?.Dispose();
            var pixels = desiredFontSize;
            pingFont = pi.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
            {
                var fontConfig = new SafeFontConfig { SizePx = pixels };
                toolkit.AddDalamudAssetFont(Dalamud.DalamudAsset.NotoSansCjkMedium, fontConfig);
                toolkit.AttachExtraGlyphsForDalamudLanguage(fontConfig);
            }));
        }
        using var fontScope = pingFont?.Push();
        var flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.AlwaysAutoResize;
        if (settings.LockWindows) flags |= ImGuiWindowFlags.NoMove;
        if (settings.ClickThrough) flags |= ImGuiWindowFlags.NoInputs;
        if (settings.MonitorIsVisible && settings.DisplayMode != 3)
        {
            ImGui.SetNextWindowPos(settings.MonitorPosition,
                settings.MonitorPosition != lastMonitorPosition ? ImGuiCond.Always : ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowBgAlpha(Math.Clamp(settings.MonitorBgAlpha, 0, 1));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
            bool began = false;
            try
            {
                var visible = ImGui.Begin("Ping###WaynePingMonitor", flags);
                began = true;
                if (visible)
                {
                    ImGui.SetWindowFontScale(1);
                    var color = error ? settings.MonitorErrorFontColor :
                        reading.Last.HasValue ? settings.MonitorFontColor : settings.MonitorWaitingFontColor;
                    ImGui.TextColored(color, Text(reading, settings));
                }
                var position = ImGui.GetWindowPos();
                if (position != settings.MonitorPosition) { settings.MonitorPosition = position; changed(); }
                lastMonitorPosition = position;
            }
            finally { if (began) ImGui.End(); ImGui.PopStyleVar(); }
        }
        if (settings.GraphIsVisible)
        {
            if (!ReferenceEquals(lastHistory, reading.History))
            {
                graphValues = Array.ConvertAll(reading.History, v => (float)v);
                graphMaximum = graphValues.Length == 0 ? 100 : Math.Max(100, graphValues.Max() * 1.1f);
                lastHistory = reading.History;
            }
            ImGui.SetNextWindowPos(settings.GraphPosition,
                settings.GraphPosition != lastGraphPosition ? ImGuiCond.Always : ImGuiCond.FirstUseEver);
            bool began = false;
            try
            {
                var visible = ImGui.Begin("Ping history###WaynePingGraph", flags);
                began = true;
                if (visible && graphValues.Length > 0)
                    ImGui.PlotLines("##ping", graphValues, 0, default, 0, graphMaximum, new Vector2(300, 120));
                var position = ImGui.GetWindowPos();
                if (position != settings.GraphPosition) { settings.GraphPosition = position; changed(); }
                lastGraphPosition = position;
            }
            finally { if (began) ImGui.End(); }
        }
    }

    private string Text(PingMonitor.Reading reading, PingSettings settings)
    {
        var format = (settings.DisplayMode, settings.MinimalDisplay, settings.HideAveragePing,
            settings.MicroDisplayLast, settings.MicroDisplayAverage);
        if (ReferenceEquals(textReading, reading) && textFormat == format) return monitorText;
        var latest = reading.Last.HasValue ? $"{reading.Last:F0}ms" :
            reading.State == PingMeasurementState.Waiting ? "等待中…" : "-- ms";
        if (settings.DisplayMode == 2)
        {
            var values = new List<string>(2);
            if (settings.MicroDisplayLast) values.Add(latest);
            if (settings.MicroDisplayAverage) values.Add(reading.History.Length > 0 ? $"{reading.Average:F0}ms" : "-- ms");
            monitorText = string.Join("/", values);
        }
        else
        {
            monitorText = settings.MinimalDisplay || settings.DisplayMode == 1 ? latest :
                $"Address: {reading.Address}\nPing: {latest}";
            if (!settings.HideAveragePing) monitorText += "\nAverage: " +
                (reading.History.Length > 0 ? $"{reading.Average:F2}ms" : "-- ms");
        }
        textReading = reading; textFormat = format;
        return monitorText;
    }

    public void Dispose()
    {
        try { fpsEntry?.Remove(); }
        finally
        {
            try { pingEntry?.Remove(); }
            finally
            {
                try { pingFont?.Dispose(); }
                finally { Monitor.Dispose(); }
            }
        }
    }
}
