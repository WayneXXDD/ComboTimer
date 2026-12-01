using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class EnemyHp
{
    private sealed class Entry
    {
        internal uint Id;
        internal uint? Current, Maximum;
        internal string Text = "";
        internal double Percent;
        internal int Decimals = -1;
        internal HpDisplayMode Mode;
        internal bool HadActual;
        internal uint? LabelCurrent, LabelMaximum;
    }
    private readonly Entry[] entries = Enumerable.Range(0, 8).Select(_ => new Entry()).ToArray();
    private nint host;
    private long lastSample;

    internal void Release() { host = 0; lastSample = 0; foreach (var entry in entries) entry.Id = 0; }

    internal void Draw(AtkUnitBase* addon, EnemyHpSettings settings)
    {
        if (addon == null || !addon->IsVisible || addon->UldManager.NodeList == null ||
            addon->UldManager.NodeListCount < 12) return;
        if (host != (nint)addon) { Release(); host = (nint)addon; }
        var stage = AtkStage.Instance();
        var numbers = stage == null ? null : stage->GetNumberArrayData(NumberArrayType.EnemyList);
        bool canReadIds = numbers != null && numbers->IntArray != null && numbers->Size >= 51;
        var characters = CharacterManager.Instance();
        bool sample = Stopwatch.GetElapsedTime(lastSample).TotalMilliseconds >= 100;
        if (sample) lastSample = Stopwatch.GetTimestamp();

        for (int i = 0; i < 8; i++)
        {
            var node = addon->UldManager.NodeList[4 + i];
            if (node == null || !node->IsVisible() || (int)node->Type < 1000) continue;
            var tile = (AtkComponentNode*)node;
            if (tile->Component == null || tile->Component->UldManager.NodeList == null ||
                tile->Component->UldManager.NodeListCount <= 10) continue;
            var bar = tile->Component->UldManager.NodeList[10];
            if (bar == null || !float.IsFinite(bar->ScaleX)) continue;

            uint id = canReadIds ? (uint)numbers->IntArray[8 + i * 6] : 0;
            var entry = entries[i];
            bool newEnemy = entry.Id != id;
            bool needHp = DisplayRules.NeedsActualHp(settings);
            if (sample || newEnemy || !needHp || entry.Mode != settings.DisplayMode)
            {
                entry.Id = id; entry.Current = entry.Maximum = null;
                if (needHp && id != 0 && characters != null)
                {
                    var enemy = (Character*)characters->LookupBattleCharaByEntityId(id);
                    if (enemy != null && enemy->CharacterData.MaxHealth > 0)
                    { entry.Current = enemy->CharacterData.Health; entry.Maximum = enemy->CharacterData.MaxHealth; }
                }
            }
            var actual = entry.Current.HasValue && entry.Maximum is > 0;
            double percent = settings.UseActualHp && actual ? DisplayRules.HpPercent(entry.Current!.Value, entry.Maximum!.Value)!.Value :
                Math.Clamp(bar->ScaleX, 0, 1) * 100d;
            var decimals = Math.Clamp(settings.DecimalPlaces, 0, 2);
            if (entry.Text.Length == 0 || newEnemy || entry.Percent != percent || entry.Decimals != decimals ||
                entry.Mode != settings.DisplayMode || entry.HadActual != actual ||
                entry.LabelCurrent != entry.Current || entry.LabelMaximum != entry.Maximum)
            {
                entry.Text = DisplayRules.HpLabel(percent, entry.Current, entry.Maximum, settings);
                entry.Percent = percent; entry.Decimals = decimals; entry.Mode = settings.DisplayMode;
                entry.HadActual = actual; entry.LabelCurrent = entry.Current; entry.LabelMaximum = entry.Maximum;
            }
            var label = entry.Text;
            var scale = Math.Clamp(settings.Size, .1f, 5);
            var size = ImGui.CalcTextSize(label) * scale;
            var position = new Vector2(addon->X + node->X * addon->Scale - 2,
                addon->Y + (node->Y + node->Height / 2f) * addon->Scale);
            position += new Vector2(settings.OffsetX - (settings.IsLeftAligned ? 0 : size.X),
                settings.OffsetY - size.Y / 2);
            var color = settings.LowHpEnabled && percent <= Math.Clamp(settings.LowHpThreshold, 0, 100)
                ? settings.LowHpColor : settings.Color ?? ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            ImGui.SetNextWindowViewport(ImGui.GetMainViewport().ID);
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().Pos + position);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(settings.PaddingX, settings.PaddingY));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, settings.FrameBorder);
            ImGui.PushStyleColor(ImGuiCol.Border, settings.FrameBorderColor);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, settings.BGColor ?? ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg]);
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            bool began = false;
            try
            {
                var visible = ImGui.Begin("##WayneEnemyHp" + i, ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoTitleBar |
                    ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing);
                began = true;
                if (visible)
                {
                    ImGui.SetWindowFontScale(scale);
                    ImGui.TextUnformatted(label);
                }
            }
            finally
            {
                if (began) ImGui.End();
                ImGui.PopStyleColor(3); ImGui.PopStyleVar(3);
            }
        }
    }
}
