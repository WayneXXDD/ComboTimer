using System.Text.Json;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private IndependentSettings? preview;
    private bool previewHq;
    private void ImportUi()
    {
        ImGui.Separator();
        if(ImGui.Button("預覽舊設定 (新月島、職業順序、交付 HQ、丟棄清單)"))
        {
            preview=null;
            try
            {
                var source=IslandProfile.Read(drDirectory ?? throw new IOException());
                preview=source.Options;
                previewHq=source.Quality;
                status="";
            }
            catch(Exception){status="缺少相容的舊設定。仍可直接在 Nexus 設定。";}
        }
        if(preview is not {} v) return;
        ImGui.TextWrapped($"標示 胡蘿蔔 {v.MarkCarrots}  調查點 {v.MarkSurvey}  寶箱 {v.MarkChests}  CE {v.MarkCe}  FATE {v.MarkFates}");
        ImGui.TextWrapped($"開箱 {v.OpenChest}  距離 {v.Range}  CE 下坐騎 {v.ArriveCe}  FATE 下坐騎 {v.ArriveFate}  手動中斷 {v.Interrupt}  允許 HQ 交付 {previewHq}");
        ImGui.TextWrapped($"情報面板 {v.ShowInfoButtons}  狂戰士面向 {v.FaceRage}  技能替換 {v.ReplaceRage}  技能拖曳 {v.DragActions}");
        ImGui.TextWrapped("職業順序 "+string.Join(" ",v.Order));
        ImGui.TextWrapped($"合併 {v.Discard.Count} 筆丟棄清單，不會執行丟棄。");
        bool blocked=pi.InstalledPlugins.Any(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        bool apply=ImGui.Button("套用以上設定 (不變更主開關)");
        ImGui.BeginDisabled(blocked);
        bool enable=ImGui.Button("套用並啟用 11 項 (包含 HQ 自動交付)");
        ImGui.EndDisabled();
        if(blocked) ImGui.TextDisabled("請先停用舊插件，再啟用 11 項。");
        if(apply || (enable && !blocked))
        {
            cfg.MarkCarrots=v.MarkCarrots; cfg.MarkFates=v.MarkFates; cfg.MarkChests=v.MarkChests;
            cfg.MarkCe=v.MarkCe;cfg.MarkSurvey=v.MarkSurvey;cfg.OpenChest=v.OpenChest;
            cfg.DismountCe=v.ArriveCe;cfg.DismountFate=v.ArriveFate;cfg.Interrupt=v.Interrupt;cfg.Range=v.Range;cfg.Order=v.Order;
            cfg.ShowInfoButtons=v.ShowInfoButtons;cfg.FaceRage=v.FaceRage;cfg.ReplaceRage=v.ReplaceRage;cfg.DragActions=v.DragActions;
            submit.SubmitHighQuality=previewHq;
            cfg.Discard=cfg.Discard.Union(v.Discard).ToList();
            if(enable)
            {
                cfg.Enabled.UnionWith(Enumerable.Range(32,10));
                submit.SubmitItems=true;
                cfg.FillSets=true;
                CheckSources();
            }
            preview=null;changed();
        }
        ImGui.SameLine();
        if(ImGui.Button("取消匯入")) preview=null;
    }
}
