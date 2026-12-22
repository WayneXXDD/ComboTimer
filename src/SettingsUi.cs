using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace WayneComboTimer;

internal sealed partial class SettingsUi : IDisposable
{
    internal static readonly string[] Names = ["Combo Timer", "EnemyListHP", "EnemyListDebuffs", "Distance", "BigPlayerDebuffs", "FPS Plugin", "PingPlugin"];
    internal static IReadOnlyList<string> Sources => SourceConflictGuard.Sources;
    private readonly IDalamudPluginInterface pi;
    private readonly Configuration c;
    private readonly IPluginLog log;
    private readonly Func<int, string?> conflictReason;
    private readonly Action changed;
    private readonly Func<int, string?> runtimeStatus;
    private readonly ObjectScaleUi objectScale;
    private readonly MovementSpeedUi movementSpeed;
    private readonly UiEnhancementUi uiEnhancements;
    private readonly RoutineToolsUi routines;
    private readonly SecretUi secret;
    private readonly CameraZoomUi cameraZoom;
    private readonly FateFarmUi fateFarm;
    private readonly FateSupportUi fateSupport;
    private readonly IFontHandle? font;
    private readonly bool[] importSelection = new bool[7];
    private ImportPreview? importPreview;
    private ImportPreview? undoImport;
    private bool requestImport;
    private string importMessage = "";
    private float previewSeconds = 57.83f;
    private float previewHp = 93.47f;
    private const string ImportPopup = "匯入原設定###WayneComboImport";
    private int selected;
    internal required NexusTools Tools { get; init; }
    private bool open;
    private bool resize = true;
    internal bool EditComboIcons { get; set; }
    internal bool EditComboCountdown { get; set; }
    internal string PingStatus { get; set; } = "正在取得測量位址...";

    internal SettingsUi(IDalamudPluginInterface pi, Configuration config, IPluginLog log,
        Func<int, string?> conflictReason, Action changed, Func<int, string?> runtimeStatus,
        ObjectScaleUi objectScale, MovementSpeedUi movementSpeed,
        UiEnhancementUi uiEnhancements, RoutineToolsUi routines, SecretUi secret, CameraZoomUi cameraZoom, FateFarmUi fateFarm, FateSupportUi fateSupport)
    {
        this.pi = pi; c = config; this.log = log; this.conflictReason = conflictReason; this.changed = changed; this.runtimeStatus = runtimeStatus;
        this.objectScale = objectScale; this.movementSpeed = movementSpeed; this.uiEnhancements = uiEnhancements; this.routines = routines; this.secret = secret; this.cameraZoom = cameraZoom;
        this.fateFarm = fateFarm;
        this.fateSupport = fateSupport;
        c.Panel ??= new();
        foreach (var group in FeatureCategories.All)
            foreach (int id in group.Features)
            {
                labels[id] = FeatureName(id);
                index[id] = PanelIndex.Entry(id, group.Name, labels[id]);
            }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msjh.ttc");
        if (File.Exists(path))
        {
            font = pi.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
            {
                toolkit.AddFontFromFile(path, new SafeFontConfig
                {
                    SizePx = 17,
                    // Include Latin symbols, punctuation, arrows and full-width forms as well as CJK.
                    GlyphRanges = [0x20, 0xff, 0x2000, 0x206f, 0x2190, 0x22ff,
                        0x3000, 0x30ff, 0x3400, 0x9fff, 0xff00, 0xffef, 0]
                });
            }));
        }
    }

    internal void Open(int page = 0) { SelectPage(page); enabledOnly = false; Filter(""); open = true; }

    internal void Draw()
    {
        if (!open) return;
        using var scope = font?.Push();
        using var glass = new GlassPanel(c.Panel);
        var scale = ImGui.GetIO().FontGlobalScale;
        var expanded = SettingsWindowLayout.ExpandedSize(c.WindowSize);
        if (expanded != c.WindowSize) { c.WindowSize = expanded; changed(); }
        if (resize)
            ImGui.SetNextWindowSize(expanded, ImGuiCond.Always);
        else
            ImGui.SetNextWindowSize(expanded, ImGuiCond.FirstUseEver);
        resize = false;
        ImGui.SetNextWindowSizeConstraints(new Vector2(300, 120), new Vector2(float.MaxValue, float.MaxValue));
        ImGui.SetNextWindowCollapsed(c.Collapsed, ImGuiCond.Always);
        var flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        var style = ImGui.GetStyle();
        var previousMenuPosition = style.WindowMenuButtonPosition;
        bool visible;
        // Keep native titlebar-only collapsing and size restoration, with the toggle on the right.
        try
        {
            style.WindowMenuButtonPosition = ImGuiDir.Right;
            visible = ImGui.Begin("Nexus HUD###WayneComboTimer", ref open, flags);
        }
        finally { style.WindowMenuButtonPosition = previousMenuPosition; }
        bool collapsedThisFrame = ImGui.IsWindowCollapsed();
        if (c.Collapsed != collapsedThisFrame) { c.Collapsed = collapsedThisFrame; changed(); }
        try
        {
        if (visible && !collapsedThisFrame)
        {
            if (glass.Active) glass.DrawFinish(c.Panel);
            var size = SettingsWindowLayout.CaptureExpanded(collapsedThisFrame, ImGui.GetWindowSize(), c.WindowSize);
            if (size != c.WindowSize) { c.WindowSize = size; changed(); }
            if (DrawSidebar(scale, glass)) DrawPage(glass);
        }
        if (requestImport) { ImGui.OpenPopup(ImportPopup); requestImport = false; }
        DrawImportDialog();
        }
        finally { ImGui.End(); }
    }

    private void DrawPage(GlassPanel glass)
    {
        bool visible = ImGui.BeginChild("settings", new Vector2(0, 0), glass.Active);
        try
        {
            if (!visible) return;
            if (lastPage != selected) { ImGui.SetScrollY(0); lastPage = selected; }
            if (glass.Active) glass.Heading(labels[selected]);
            else { ImGui.TextUnformatted(labels[selected]); ImGui.Separator(); }
            var selectedConflict = selected < Names.Length ? conflictReason(selected) : null;
            if (selectedConflict is not null)
            {
                ImGui.TextWrapped(selectedConflict);
                ImGui.TextWrapped("衝突期間無法勾選. 關閉原插件或 SimpleTweaks 的 Combo Timer 後, 再手動勾選此功能. ");
                if (ImGui.Button("開啟原插件清單")) pi.OpenPluginInstallerTo(searchText: Sources[selected]);
                ImGui.Separator();
            }
            var runtime = selected < Names.Length ? runtimeStatus(selected) : null;
            if (runtime is not null) { ImGui.TextWrapped(runtime); ImGui.Separator(); }
            switch (selected)
            {
                case 0: Combo(); break;
                case 1: EnemyHp(); break;
                case 2: EnemyDebuffs(); break;
                case 3: Distances(); break;
                case 4: Float("減益縮放", c.PersonalDebuffs.Scale, v => c.PersonalDebuffs.Scale = v, .5f, 4); break;
                case 5: Fps(); break;
                case 6: Ping(); break;
                case 7: objectScale.Draw(); break;
                case 8: movementSpeed.Draw(); break;
                case 10: uiEnhancements.Draw(0); break;
                case 11: uiEnhancements.Draw(1); break;
                case >= 12 and <= 16: routines.Draw(selected - 12); break;
                case >= 17 and <= 22: secret.Draw(selected - 17); break;
                case 23: cameraZoom.Draw(); break;
                case >= 32: Tools.Draw(selected); break;
                case FeatureCategories.AutoFate: fateFarm.Draw(); break;
                case FeatureCategories.FateDependencies: fateFarm.DrawDependencies(); break;
                case >= FeatureCategories.FateGreens and <= FeatureCategories.FateItemSubmit: fateSupport.Draw(selected); break;
            }
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.TextDisabled("設定自動儲存");
        }
        finally { ImGui.EndChild(); }
    }

    private static string FeatureName(int feature)
    {
        string english = feature switch
        {
            >= 32 => NexusTools.Names[feature - 32],
            7 => "Object Scale", 8 => "Movement Speed",
            10 => "Larger Dye Preview", 11 => "Larger IME", 23 => "Camera Zoom",
            FeatureCategories.AutoFate => "Auto FATE（自動完成 FATE）",
            FeatureCategories.FateDependencies => "Dependencies（前置插件）",
            >= FeatureCategories.FateGreens and <= FeatureCategories.FateItemSubmit => FateSupportUi.Name(feature),
            >= 12 and <= 16 => RoutineRules.Names[feature - 12],
            >= 17 and <= 22 => SecretRules.Names[feature - 17],
            _ => Names[feature],
        };
        return FeatureLabels.For(feature,english);
    }

    private bool EnabledForList(int feature) => feature != FeatureCategories.FateDependencies &&
        (feature >= 32 ? Tools.Enabled(feature) : FeatureCategories.IsFateSupport(feature) ? fateSupport.Enabled(feature) : feature == FeatureCategories.AutoFate ? fateFarm.Enabled : feature == 23 ? cameraZoom.Enabled : feature < Names.Length ? c.Modules[feature]
                : feature == 7 ? objectScale.Enabled : feature == 8 ? movementSpeed.Enabled
                : feature < 12 ? uiEnhancements.Enabled(feature - 10)
                : feature < 17 ? routines.Enabled(feature - 12) : secret.Enabled(feature - 17));

    private void DrawFeatureEntry(int feature, bool initial, GlassPanel glass)
    {
        if (feature == FeatureCategories.FateDependencies)
        {
            ImGui.Indent(ImGui.GetFrameHeightWithSpacing());
            if (ImGui.Selectable(labels[feature], selected == feature)) SelectPage(feature);
            ImGui.Unindent(ImGui.GetFrameHeightWithSpacing());
            return;
        }
        ImGui.PushID(feature);
        try
        {
            bool support = FeatureCategories.IsFateSupport(feature);
            string? conflict = feature >= 32 ? Tools.Block(feature) : feature == FeatureCategories.AutoFate || support ? null : feature == 23 ? cameraZoom.BlockReason : feature < Names.Length ? conflictReason(feature)
                : feature == 7 ? (objectScale.Blocked ? "DR 的 Object Scale 已啟用或狀態無法確認。" : null)
                : feature == 8 ? movementSpeed.BlockReason
                : feature < 12 ? uiEnhancements.BlockReason(feature - 10)
                : feature < 17 ? routines.BlockReason(feature - 12) : secret.BlockReason(feature - 17);
            bool enabled = initial;
            bool toggled;
            ImGui.BeginDisabled(conflict is not null && !enabled);
            try
            {
                toggled = glass.Active
                    ? glass.Switch(ref enabled, ref switches[feature], c.Panel.Motion, !drawn[feature])
                    : ImGui.Checkbox("##enabled", ref enabled);
                drawn[feature] = glass.Active;
            }
            finally { ImGui.EndDisabled(); }
            if (toggled)
            {
                if (feature >= 32) Tools.Set(feature, enabled);
                else if (support) fateSupport.SetEnabled(feature, enabled);
                else if (feature == FeatureCategories.AutoFate) fateFarm.SetEnabled(enabled);
                else if (feature == 23) cameraZoom.SetEnabled(enabled);
                else if (feature == 7) objectScale.SetEnabled(enabled);
                else if (feature == 8) movementSpeed.SetEnabled(enabled);
                else if (feature is 10 or 11) uiEnhancements.SetEnabled(feature - 10, enabled);
                else if (feature >= 17) secret.SetEnabled(feature - 17, enabled);
                else if (feature >= 12) routines.SetEnabled(feature - 12, enabled);
                else
                {
                    c.Modules[feature] = enabled;
                    if (feature == 0 && !enabled) EditComboIcons = EditComboCountdown = false;
                    if (feature == 2) c.EnemyDebuffs.Enabled = enabled;
                    if (feature == 5) c.Fps.Enable = enabled;
                    changed();
                }
            }
            if (conflict is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(conflict);
            ImGui.SameLine();
            var label=labels[feature];
            var position=ImGui.GetCursorScreenPos();
            float width=Math.Max(80,ImGui.GetContentRegionAvail().X);
            float textHeight = ImGui.CalcTextSize(label,false,width).Y;
            float height = glass.Active ? Math.Max(ImGui.GetFrameHeight(), textHeight) : textHeight;
            if (glass.Active && selected == feature)
            {
                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(position - new Vector2(4, 0), position + new Vector2(-1, height),
                    ImGui.GetColorU32(glass.Accent), 2);
            }
            if (ImGui.Selectable("##feature",selected==feature,ImGuiSelectableFlags.None,new Vector2(width,height))) SelectPage(feature);
            var next=ImGui.GetCursorScreenPos();
            if (!ImGui.IsItemVisible()) { ImGui.Spacing(); return; }
            if (glass.Active) position.Y += (height - textHeight) / 2;
            ImGui.SetCursorScreenPos(position); ImGui.PushTextWrapPos(ImGui.GetCursorPosX()+width);
            ImGui.TextUnformatted(label); ImGui.PopTextWrapPos(); ImGui.SetCursorScreenPos(next);
            ImGui.Spacing();
        }
        finally { ImGui.PopID(); }
    }

    private void DrawImportDialog()
    {
        bool popupOpen = true;
        ImGui.SetNextWindowSize(new Vector2(720, 640), ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(520, 480), new Vector2(1600, 1200));
        if (!ImGui.BeginPopupModal(ImportPopup, ref popupOpen, ImGuiWindowFlags.None)) return;
        try
        {
            ImGui.TextWrapped("只匯入勾選的功能, 保留目前各功能的開關. 先讀取預覽, 再決定是否套用. ");
            for (int i = 0; i < Names.Length; i++)
                if (ImGui.Checkbox(Names[i] + "##import", ref importSelection[i]))
                { importPreview = null; importMessage = ""; }

            if (ImGui.Button("讀取預覽"))
            {
                var directory = pi.ConfigDirectory.Parent?.FullName;
                if (directory is null) importMessage = "找不到原設定資料夾. ";
                else
                {
                    importPreview = ImportPreview.Create(c.Snapshot(), directory,
                        Enumerable.Range(0, 7).Where(i => importSelection[i]));
                    foreach (var result in importPreview.Results)
                        if (result.Error is not null) log.Warning(result.Error, "Could not preview settings from {Module}.", Names[result.Module]);
                    importMessage = importPreview.Modules.Count == 0 ? "沒有可匯入的設定. " :
                        importPreview.HasChanges ? "以下差異尚未套用. " : "所選功能與目前設定相同. ";
                }
            }
            ImGui.SameLine();
            ImGui.BeginDisabled(importPreview is null || !importPreview.HasChanges);
            if (ImGui.Button("套用預覽"))
            {
                c.ApplyImportedSnapshot(importPreview!.After, importPreview.Modules);
                undoImport = importPreview; importPreview = null;
                importMessage = "已套用所選功能. 可還原上次匯入, 其他功能設定不變. ";
                changed();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(undoImport is null);
            if (ImGui.Button("還原上次匯入"))
            {
                c.ApplyImportedSnapshot(undoImport!.Before, undoImport.Modules);
                undoImport = null; importPreview = null;
                importMessage = "已還原上次匯入影響的功能. ";
                changed();
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("只保留本次插件執行期間最後一次匯入的還原記錄. ");
            if (importMessage.Length != 0) ImGui.TextWrapped(importMessage);
            ImGui.Separator();
            ImGui.BeginChild("import-differences", new Vector2(0, -45), true);
            try
            {
            if (importPreview is { } preview)
            {
                foreach (var result in preview.Results)
                    ImGui.TextWrapped(Names[result.Module] + ": " + result.Message);
                ImGui.Separator();
                foreach (var difference in preview.Changes)
                    ImGui.TextWrapped(Names[difference.Module] + " / " + difference.Path + ": " +
                        difference.Before + " -> " + difference.After);
            }
            }
            finally { ImGui.EndChild(); }
            if (ImGui.Button("關閉")) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }

    private void Combo()
    {
        var next = c.NextCombo;
        bool cards = c.Panel.Mode != 0;
        if (!cards || ImGui.CollapsingHeader("連擊圖示", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Check("顯示下一段連擊圖示", next.Enabled, v => { next.Enabled = v; if (!v) EditComboIcons = false; });
            if (next.Enabled)
            {
                if (ImGui.Button(EditComboIcons ? "鎖定圖示位置" : "解鎖圖示位置 (拖曳定位)"))
                    EditComboIcons = !EditComboIcons;
                ComboPosition("圖示位置", next.IconAnchor ?? ComboHintLayout.LegacyIconAnchor(new(-45f + c.OffsetX, 15f + c.OffsetY), next),
                    v => next.IconAnchor = v);
                Check("顯示連擊圖示共用外框", next.FrameEnabled, v => next.FrameEnabled = v);
                Float("技能圖示大小", next.IconSize, v => next.IconSize = v, 16, 128);
                Float("圖示上下間距", next.IconGap, v => next.IconGap = v, 0, 40);
                if (ImGui.Button("重設圖示位置"))
                {
                    next.Offset = new(-205, -180); next.IconSize = 72; next.IconGap = 8;
                    next.IconAnchor = ComboHintLayout.LegacyIconAnchor(new(-45f + c.OffsetX, 15f + c.OffsetY), next);
                    changed();
                }
            }
            if (!cards || ImGui.TreeNode("操作說明"))
            {
                ImGui.TextWrapped("解鎖後直接拖曳外框. 按右上角 X 鎖定, 重新載入插件也會鎖定. ");
                ImGui.TextWrapped("圖示與倒數位置各自獨立, 關閉圖示不會移動倒數. ");
                ImGui.TextWrapped("X 往右增加, Y 往下增加. 倒數偏移 0, 0 是原本 Simple Tweaks 的位置. ");
                ImGui.TextWrapped("圖示依目前連段與加成顯示當下可用技能, 有多個選項時一起顯示. ");
                if (cards) ImGui.TreePop();
            }
        }
        if (!cards) { ImGui.Separator(); ImGui.TextUnformatted("連段倒數"); }
        if (!cards || ImGui.CollapsingHeader("連段倒數", ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (ImGui.Button(EditComboCountdown ? "鎖定倒數位置" : "解鎖倒數位置 (拖曳定位)"))
                EditComboCountdown = !EditComboCountdown;
            ComboPosition("倒數位置微調", next.CountdownOffset, v => next.CountdownOffset = v);
            if (ImGui.Button("倒數回到原本 Simple Tweaks 位置"))
            { next.CountdownOffset = Vector2.Zero; changed(); }
            Check("隱藏 Combo 文字", c.NoComboText, v => c.NoComboText = v);
            Check("常駐顯示", c.AlwaysVisible, v => c.AlwaysVisible = v);
            Int("字體大小 (兩種模式共用)", c.FontSize, v => c.FontSize = v, 6, 255);
            Int("小數位數", c.DecimalPlaces, v => c.DecimalPlaces = v, 0, 4);
            Color("文字顏色", c.Color, v => c.Color = v);
            Color("外框顏色", c.EdgeColor, v => c.EdgeColor = v);
            Check("補前導零", c.LeadingZero, v => c.LeadingZero = v);
            Check("使用替代介面掛載點", c.UseScreenText, v => c.UseScreenText = v);
            ImGui.Spacing();
        }
        var visual = c.ComboVisual;
        if (!cards) ImGui.Separator();
        if (!cards || ImGui.CollapsingHeader("警示與時間條", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Check("剩餘時間警示變色", visual.WarningEnabled, v => visual.WarningEnabled = v);
            if (visual.WarningEnabled)
            {
                Float("警示秒數", visual.WarningSeconds, v =>
                    { visual.WarningSeconds = v; visual.CriticalSeconds = Math.Min(visual.CriticalSeconds, v); }, 0, 300);
                Float("危險秒數", visual.CriticalSeconds, v => visual.CriticalSeconds = v, 0, visual.WarningSeconds);
                Color("警示顏色", visual.WarningColor, v => visual.WarningColor = v);
                Color("危險顏色", visual.CriticalColor, v => visual.CriticalColor = v);
            }
            Check("顯示時間進度條", visual.ProgressBarEnabled, v => visual.ProgressBarEnabled = v);
            if (visual.ProgressBarEnabled)
            {
                Float("時間條寬度", visual.ProgressWidth, v => visual.ProgressWidth = v, 16, 600);
                Float("時間條高度", visual.ProgressHeight, v => visual.ProgressHeight = v, 1, 40);
                Position("時間條偏移", visual.ProgressOffset, v => visual.ProgressOffset = v);
                Color("時間條背景", visual.ProgressBackground, v => visual.ProgressBackground = v);
            }
        }
        ImGui.Spacing();
        ImGui.TextUnformatted("內容與顏色預覽");
        ImGui.SetNextItemWidth(170);
        ImGui.DragFloat("預覽剩餘秒數", ref previewSeconds, .1f, 0, 120);
        var previewColor = DisplayRules.ComboColor(c.Color, visual, previewSeconds);
        ImGui.TextColored(previewColor, (c.NoComboText ? "" : "Combo\n") +
            previewSeconds.ToString("F" + Math.Clamp(c.DecimalPlaces, 0, 4)));
        if (visual.ProgressBarEnabled)
        {
            ImGui.PushStyleColor(ImGuiCol.PlotHistogram, previewColor);
            ImGui.PushStyleColor(ImGuiCol.FrameBg, visual.ProgressBackground);
            ImGui.ProgressBar(Math.Clamp(previewSeconds / Math.Max(60, previewSeconds), 0, 1),
                new Vector2(visual.ProgressWidth, Math.Max(5, visual.ProgressHeight)), "");
            ImGui.PopStyleColor(2);
        }
    }

    private void EnemyHp()
    {
        var s = c.EnemyHp;
        Select("血量顯示方式", (int)s.DisplayMode, v => s.DisplayMode = (HpDisplayMode)v,
            ["百分比", "目前HP", "目前 / 最大HP", "百分比+目前HP"]);
        Int("百分比小數位數", s.DecimalPlaces, v => s.DecimalPlaces = v, 0, 2);
        Check("百分比使用實際HP計算", s.UseActualHp, v => s.UseActualHp = v);
        ImGui.TextWrapped("小數以實際HP比例計算; 未取得實際HP時只顯示整數, 避免補出假小數. ");
        Check("低血量變色", s.LowHpEnabled, v => s.LowHpEnabled = v);
        if (s.LowHpEnabled)
        {
            Float("低血量門檻 %", s.LowHpThreshold, v => s.LowHpThreshold = v, 0, 100);
            Color("低血量顏色", s.LowHpColor, v => s.LowHpColor = v);
        }
        Check("靠左對齊", s.IsLeftAligned, v => s.IsLeftAligned = v);
        Int("X 位置偏移", s.OffsetX, v => s.OffsetX = v);
        Int("Y 位置偏移", s.OffsetY, v => s.OffsetY = v);
        Float("大小", s.Size, v => s.Size = v, .1f, 5);
        NullableColor("自訂文字顏色", s.Color, v => s.Color = v);
        NullableColor("自訂背景顏色", s.BGColor, v => s.BGColor = v);
        Float("邊框寬度", s.FrameBorder, v => s.FrameBorder = v, 0, 5);
        Color("邊框顏色", s.FrameBorderColor, v => s.FrameBorderColor = v);
        Float("水平留白", s.PaddingX, v => s.PaddingX = v, 0, 20);
        Float("垂直留白", s.PaddingY, v => s.PaddingY = v, 0, 20);
        ImGui.Separator();
        ImGui.TextUnformatted("內容與顏色預覽");
        ImGui.SetNextItemWidth(170);
        ImGui.DragFloat("預覽血量 %", ref previewHp, .1f, 0, 100);
        var hpColor = s.LowHpEnabled && previewHp <= s.LowHpThreshold ? s.LowHpColor : s.Color ?? Vector4.One;
        ImGui.TextColored(hpColor, DisplayRules.HpLabel(previewHp,
            (uint)Math.Round(Math.Clamp(previewHp, 0, 100) * 100), 10000, s));
    }

    private void EnemyDebuffs()
    {
        var s = c.EnemyDebuffs;
        Int("更新間隔 ms", s.UpdateInterval, v => s.UpdateInterval = v, 16, 5000);
        Int("X 位置偏移", s.GroupX, v => s.GroupX = v);
        Int("Y 位置偏移", s.GroupY, v => s.GroupY = v);
        Float("縮放", s.Scale, v => s.Scale = v, .1f, 5);
        Int("圖示間距", s.NodeSpacing, v => s.NodeSpacing = v);
        Check("從右側填入", s.FillFromRight, v => s.FillFromRight = v);
        Int("圖示寬度", s.IconWidth, v => s.IconWidth = v, 1, 128);
        Int("圖示高度", s.IconHeight, v => s.IconHeight = v, 1, 128);
        Int("圖示 X 偏移", s.IconX, v => s.IconX = v);
        Int("圖示 Y 偏移", s.IconY, v => s.IconY = v);
        Int("倒數 X 偏移", s.DurationX, v => s.DurationX = v);
        Int("倒數 Y 偏移", s.DurationY, v => s.DurationY = v);
        Int("倒數字體", s.FontSize, v => s.FontSize = v, 6, 80);
        Int("倒數留白", s.DurationPadding, v => s.DurationPadding = v, 0, 30);
        Color("倒數顏色", s.DurationTextColor, v => s.DurationTextColor = v);
        Color("倒數外框顏色", s.DurationEdgeColor, v => s.DurationEdgeColor = v);
    }

    private void Distances()
    {
        var widgets = c.Distance.DistanceWidgetConfigs;
        for (int i = 0; i < widgets.Count; i++)
        {
            var w = widgets[i];
            ImGui.PushID(i);
            ImGui.TextUnformatted(string.IsNullOrWhiteSpace(w.WidgetName) ? "距離顯示 " + (i + 1) : w.WidgetName);
            Check("啟用這個顯示項目", w.Enabled, v => w.Enabled = v);
            Select("追蹤對象", w.ApplicableTargetType, v => w.ApplicableTargetType = v,
                ["目標", "暫選目標", "焦點目標", "滑鼠目標", "場上滑鼠目標", "介面滑鼠目標", "目標與暫選目標", "目標的目標"]);
            Select("掛載位置", w.UIAttachType, v => w.UIAttachType = v,
                ["自動", "螢幕", "目標欄", "焦點目標欄", "滑鼠位置"]);
            Position("位置偏移", w.TextPosition, v => w.TextPosition = v);
            Int("字體大小", w.FontSize, v => w.FontSize = v, 6, 80);
            Int("小數位數", w.DecimalPrecision, v => w.DecimalPrecision = v, 0, 4);
            Select("文字對齊", w.FontAlignment, v => w.FontAlignment = v,
                ["左上", "上中", "右上", "左中", "置中", "右中", "左下", "下中", "右下"]);
            Check("粗體", w.FontHeavy, v => w.FontHeavy = v);
            Check("計算到目標圈邊緣", w.DistanceIsToRing, v => w.DistanceIsToRing = v);
            Float("距離修正", w.DistanceOffset_Yalms, v => w.DistanceOffset_Yalms = v, -100, 100);
            Check("顯示單位", w.ShowUnits, v => w.ShowUnits = v);
            Check("顯示距離模式標記", w.ShowDistanceModeMarker, v => w.ShowDistanceModeMarker = v);
            Check("允許負數", w.AllowNegativeDistances, v => w.AllowNegativeDistances = v);
            Check("戰鬥中隱藏", w.HideInCombat, v => w.HideInCombat = v);
            Check("非戰鬥中隱藏", w.HideOutOfCombat, v => w.HideOutOfCombat = v);
            Color("文字顏色", w.TextColor, v => w.TextColor = v);
            Color("外框顏色", w.TextEdgeColor, v => w.TextEdgeColor = v);
            Select("顏色模式", (int)DisplayRules.DistanceMode(w),
                v => DisplayRules.SetDistanceMode(w, (DistanceColorMode)v),
                ["固定顏色", "沿用目標欄顏色", "依距離變色"]);
            if (DisplayRules.DistanceMode(w) == DistanceColorMode.Distance)
            {
                Float("近距離門檻", w.NearThresholdDistance_Yalms, v => w.NearThresholdDistance_Yalms = v, 0, 100);
                Float("遠距離門檻", w.FarThresholdDistance_Yalms, v => w.FarThresholdDistance_Yalms = v, 0, 100);
                Color("近距離顏色", w.NearThresholdTextColor, v => w.NearThresholdTextColor = v);
                Color("近距離外框", w.NearThresholdTextEdgeColor, v => w.NearThresholdTextEdgeColor = v);
                Color("遠距離顏色", w.FarThresholdTextColor, v => w.FarThresholdTextColor = v);
                Color("遠距離外框", w.FarThresholdTextEdgeColor, v => w.FarThresholdTextEdgeColor = v);
            }
            Check("顯示玩家距離", w.Filters.ShowDistanceOnPlayers, v => w.Filters.ShowDistanceOnPlayers = v);
            Check("顯示戰鬥 NPC 距離", w.Filters.ShowDistanceOnBattleNpc, v => w.Filters.ShowDistanceOnBattleNpc = v);
            Check("顯示事件 NPC 距離", w.Filters.ShowDistanceOnEventNpc, v => w.Filters.ShowDistanceOnEventNpc = v);
            Check("顯示寶箱距離", w.Filters.ShowDistanceOnTreasure, v => w.Filters.ShowDistanceOnTreasure = v);
            Check("顯示水晶距離", w.Filters.ShowDistanceOnAetheryte, v => w.Filters.ShowDistanceOnAetheryte = v);
            Check("顯示採集點距離", w.Filters.ShowDistanceOnGatheringNode, v => w.Filters.ShowDistanceOnGatheringNode = v);
            Check("顯示事件物件距離", w.Filters.ShowDistanceOnEventObj, v => w.Filters.ShowDistanceOnEventObj = v);
            Check("顯示寵物距離", w.Filters.ShowDistanceOnCompanion, v => w.Filters.ShowDistanceOnCompanion = v);
            Check("顯示房屋物件距離", w.Filters.ShowDistanceOnHousing, v => w.Filters.ShowDistanceOnHousing = v);
            if (ImGui.Button("移除此項"))
            {
                widgets.RemoveAt(i); changed(); ImGui.PopID(); return;
            }
            ImGui.Separator();
            ImGui.PopID();
        }
        if (widgets.Count < 32 && ImGui.Button("新增距離顯示")) { widgets.Add(new()); changed(); }
    }

    private void Fps()
    {
        var s = c.Fps;
        Check("顯示小數", s.ShowDecimals, v => s.ShowDecimals = v);
        Check("顯示平均值", s.ShowAverage, v => s.ShowAverage = v);
        Check("顯示最低值", s.ShowMinimum, v => s.ShowMinimum = v);
        Check("隱藏標籤", s.NoLabels, v => s.NoLabels = v);
        Check("使用 fps 後綴", s.AlternativeFPSLabel, v => s.AlternativeFPSLabel = v);
        Check("顯示滑鼠提示", s.DtrTooltip, v => s.DtrTooltip = v);
        Check("點擊 DTR 開啟設定", s.DtrOpenSettings, v => s.DtrOpenSettings = v);
        Int("歷史樣本數", s.HistorySnapshotCount, v => s.HistorySnapshotCount = v, 1, 3600);
    }

    private void Ping()
    {
        ImGui.TextWrapped(PingStatus);
        ImGui.Separator();
        var s = c.Ping;
        Select("顯示模式", s.DisplayMode, v => s.DisplayMode = v, ["完整浮窗", "精簡浮窗", "微型浮窗", "DTR"]);
        Select("測量方式", s.TrackingMode, v => s.TrackingMode = v, ["自動", "ICMP", "Windows API"]);
        Check("顯示浮窗", s.MonitorIsVisible, v => s.MonitorIsVisible = v);
        Check("顯示歷史圖", s.GraphIsVisible, v => s.GraphIsVisible = v);
        Check("鎖定視窗", s.LockWindows, v => s.LockWindows = v);
        Check("滑鼠穿透", s.ClickThrough, v => s.ClickThrough = v);
        Position("浮窗位置", s.MonitorPosition, v => s.MonitorPosition = v);
        Position("歷史圖位置", s.GraphPosition, v => s.GraphPosition = v);
        Float("字體大小", s.FontScale, v => s.FontScale = v, 8, 128);
        Float("背景透明度", s.MonitorBgAlpha, v => s.MonitorBgAlpha = v, 0, 1);
        Color("文字顏色", s.MonitorFontColor, v => s.MonitorFontColor = v);
        Color("等待中顏色", s.MonitorWaitingFontColor, v => s.MonitorWaitingFontColor = v);
        Color("錯誤顏色", s.MonitorErrorFontColor, v => s.MonitorErrorFontColor = v);
        Check("精簡數值顯示", s.MinimalDisplay, v => s.MinimalDisplay = v);
        Check("隱藏平均值", s.HideAveragePing, v => s.HideAveragePing = v);
        Check("微型顯示目前值", s.MicroDisplayLast, v => s.MicroDisplayLast = v);
        Check("微型顯示平均值", s.MicroDisplayAverage, v => s.MicroDisplayAverage = v);
        Check("DTR 顯示目前值", s.ServerBarDisplayLast, v => s.ServerBarDisplayLast = v);
        Check("DTR 顯示平均值", s.ServerBarDisplayAverage, v => s.ServerBarDisplayAverage = v);
        Check("隱藏錯誤顯示", s.HideErrors, v => s.HideErrors = v);
        Check("過場中隱藏", s.HideOverlaysDuringCutscenes, v => s.HideOverlaysDuringCutscenes = v);
        Int("平均值樣本數", s.PingQueueSize, v => s.PingQueueSize = v, 1, 300);
    }

    private void Check(string label, bool value, Action<bool> set)
    {
        if (ImGui.Checkbox(label, ref value)) { set(value); changed(); }
    }
    private void Int(string label, int value, Action<int> set, int min = -5000, int max = 5000)
    {
        ImGui.SetNextItemWidth(170);
        if (ImGui.DragInt(label, ref value, 1, min, max)) { set(Math.Clamp(value, min, max)); changed(); }
    }
    private void Float(string label, float value, Action<float> set, float min, float max)
    {
        ImGui.SetNextItemWidth(170);
        if (ImGui.DragFloat(label, ref value, .001f, min, max)) { set(Math.Clamp(value, min, max)); changed(); }
    }
    private void Color(string label, Vector4 value, Action<Vector4> set)
    {
        if (ImGui.ColorEdit4(label, ref value)) { set(value); changed(); }
    }
    private void NullableColor(string label, Vector4? value, Action<Vector4?> set)
    {
        bool enabled = value.HasValue;
        if (ImGui.Checkbox(label, ref enabled)) { set(enabled ? Vector4.One : null); changed(); }
        if (enabled)
        {
            var color = value ?? Vector4.One;
            ImGui.PushID(label);
            if (ImGui.ColorEdit4("##color", ref color)) { set(color); changed(); }
            ImGui.PopID();
        }
    }
    private void ComboPosition(string label, Vector2 value, Action<Vector2> set)
    {
        ImGui.PushID(label);
        try
        {
            ImGui.TextUnformatted(label);
            bool inline = c.Panel.Mode != 0 && ImGui.GetContentRegionAvail().X > 370 + 2 * ImGui.GetTextLineHeight();
            ImGui.SetNextItemWidth(160);
            bool edited = ImGui.InputFloat("X", ref value.X, 1f, 10f, "%.1f");
            if (inline) ImGui.SameLine();
            ImGui.SetNextItemWidth(160);
            edited |= ImGui.InputFloat("Y", ref value.Y, 1f, 10f, "%.1f");
            if (edited && ComboHintLayout.Finite(value)) { set(value); changed(); }
        }
        finally { ImGui.PopID(); }
    }

    private void Position(string label, Vector2 value, Action<Vector2> set)
    {
        ImGui.SetNextItemWidth(220);
        if (ImGui.DragFloat2(label, ref value)) { set(value); changed(); }
    }
    private void Select(string label, int value, Action<int> set, string[] options)
    {
        ImGui.SetNextItemWidth(200);
        if (ImGui.Combo(label, ref value, options, options.Length)) { set(value); changed(); }
    }
    public void Dispose() => font?.Dispose();
}
