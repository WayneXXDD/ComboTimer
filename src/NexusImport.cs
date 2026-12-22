using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private InventoryProfile? preview;
    private string importError="";
    private void ImportUi()
    {
        ImGui.Separator();
        if(ImGui.Button("預覽 DR 設定 (Inventory 四項及 Auto Submit)"))
        {
            preview=null;
            importError="";
            try {preview=InventoryProfile.Read(drDirectory ?? throw new IOException());}
            catch(Exception){importError="無法完整讀取 DR 的丟棄清單及交付設定。現有設定未變更。";}
        }
        if(importError!="") ImGui.TextWrapped(importError);
        if(preview is not {} v)return;
        ImGui.TextWrapped($"合併丟棄清單 {v.Items.Count} 筆，不會執行丟棄。允許 HQ 交付 {v.Quality}");
        ImGui.TextWrapped("商店資訊、裝備及投影台沿用 Nexus 設定。啟用五項會開啟套裝自動填入。");
        bool apply=ImGui.Button("套用設定 (保留開關)");
        bool blocked=conflicts.Count!=0 || Conflict("AutoRequestItemSubmit",SourceCount())!=null;
        ImGui.BeginDisabled(blocked);
        bool enable=ImGui.Button("套用並啟用 5 項");
        ImGui.EndDisabled();
        if(blocked) ImGui.TextWrapped("請先關閉 DR / FDR 重複的五項功能並等候確認。");
        if(apply || (enable && !blocked))
        {
            if(enable)
            {
                CheckSources();
                if(conflicts.Count!=0 || Conflict("AutoRequestItemSubmit",SourceCount())!=null)return;
                cfg.Enabled.UnionWith([33,34,35,36]);
                submit.SubmitItems=true;
                cfg.FillSets=true;
            }
            submit.SubmitHighQuality=v.Quality;
            cfg.Discard=cfg.Discard.Union(v.Items).ToList();
            preview=null;
            changed();
        }
        ImGui.SameLine();
        if(ImGui.Button("取消匯入"))preview=null;
    }
}
