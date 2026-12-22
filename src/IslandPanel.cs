using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using GameAction = Lumina.Excel.Sheets.Action;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private bool jobWindow;
    private int previewJob = -1;
    private readonly Dictionary<byte,string> shortNames = new();
    private readonly Dictionary<byte,List<(uint id,uint icon,string name)>> actionRows = new();
    private void CloseJobs()
    {
        jobWindow=false;
        previewJob=-1;
        dragAction=0;
    }

    private void InfoButtons()
    {
        var addon=gui.GetAddonByName<AtkUnitBase>("MKDInfo");
        if(addon==null || !addon->IsVisible || !addon->IsReady || addon->RootNode==null) return;
        var anchor=addon->GetNodeById(67);
        if(anchor==null || !anchor->IsVisible()) return;
        float scale=addon->GetScale();
        if(scale is <.3f or >4 || !float.IsFinite(scale)) return;
        var origin=ImGui.GetMainViewport().Pos+new Vector2(anchor->ScreenX,anchor->ScreenY)
            +new Vector2(58,128)*scale;
        ImGui.SetNextWindowPos(origin);
        ImGui.SetNextWindowSize(new Vector2(40,64)*scale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize,Vector2.One);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize,0);
        bool visible=ImGui.Begin("##NexusOCButtons",ImGuiWindowFlags.NoDecoration|ImGuiWindowFlags.NoSavedSettings|
            ImGuiWindowFlags.NoBackground|ImGuiWindowFlags.NoFocusOnAppearing|ImGuiWindowFlags.NoMove|ImGuiWindowFlags.NoNav);
        try
        {
            if(!visible) return;
            var draw=ImGui.GetWindowDrawList();
            var size=new Vector2(35,32)*scale;
            ImGui.SetCursorScreenPos(origin);
            if(ImGui.InvisibleButton("##OCMap",size))
            {
                var map=AgentMap.Instance();
                if(map!=null)
                {
                    if(map->IsAgentActive()) map->Hide();
                    else map->OpenMap(client.MapId,client.TerritoryType,string.Empty,(FFXIVClientStructs.FFXIV.Client.UI.Agent.MapType)1);
                }
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("地圖");
            var icon=textures.GetFromGameIcon(new GameIconLookup(60561)).GetWrapOrDefault();
            if(icon!=null) draw.AddImage(icon.Handle,origin,origin+size);
            else DrawSymbol(origin+size/2,"\uf279");
            origin.Y+=size.Y;
            ImGui.SetCursorScreenPos(origin);
            if(ImGui.InvisibleButton("##OCSettings",size)) OpenToolsPage?.Invoke(39);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("新月島助手");
            DrawSymbol(origin+size/2,"\uf013");
        }
        finally { ImGui.End(); ImGui.PopStyleVar(3); }
    }

    private static void DrawSymbol(Vector2 center,string glyph)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        try
        {
            var p=center-ImGui.CalcTextSize(glyph)/2;
            var draw=ImGui.GetWindowDrawList();
            draw.AddText(p+Vector2.One,0xff221300,glyph);
            draw.AddText(p,0xffe4f7ff,glyph);
        }
        finally {ImGui.PopFont();}
    }

    private void DrawIslandJobs()
    {
        bool nativeOpen=Visible("MKDSupportJobList");
        if(!jobWindow && !nativeOpen) return;
        if(!Visible("MKDInfo")) { CloseJobs();return; }
        if(ImGui.IsKeyPressed(ImGuiKey.Escape)) { CloseJobs();return; }
        var state=PublicContentOccultCrescent.GetState();
        if(state==null || state->SupportJobLevels.Length<24) { CloseJobs();return; }
        LoadJobs();
        if(jobs.Count==0) return;
        var atlas=textures.GetFromGame("ui/uld/MKDSupportJobIcon_hr1.tex").GetWrapOrDefault();
        if(atlas==null || atlas.Width<280 || atlas.Height<280) { CloseJobs();return; }
        int current=(int)state->CurrentSupportJob;
        if(nativeOpen)
        {
            var agent=AgentMKDSupportJobList.Instance();
            if(agent==null || !agent->IsAgentActive()) return;
            agent->Hide();
            if(jobWindow) { CloseJobs(); return; }
            jobWindow=true;
            previewJob=current;
        }
        float scale=Math.Clamp(ImGui.GetIO().FontGlobalScale,.8f,2);
        var area=ImGui.GetMainViewport().WorkSize;
        scale=Math.Min(scale,Math.Min(area.X/714,area.Y/560));
        if(scale<.45f) {CloseJobs();return;}
        int rows=(jobs.Count+4)/5;
        float height=Math.Max(450,100+rows*72+(rows-1)*21);
        ImGui.SetNextWindowSize(new Vector2(700,height)*scale);
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(),ImGuiCond.FirstUseEver,new(.5f));
        bool show=ImGui.Begin("##NexusJobGrid",ImGuiWindowFlags.NoDecoration|ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            if(!show) return;
            var p=ImGui.GetWindowPos();
            var d=ImGui.GetWindowDrawList();
            var end=p+new Vector2(500,height)*scale;
            d.AddRectFilled(p,end,0xff472910,6);
            var wall=textures.GetFromGame("ui/uld/MKDWallPaper_hr1.tex").GetWrapOrDefault();
            if(wall!=null) d.AddImage(wall.Handle,p,end);
            var moon=textures.GetFromGame("ui/uld/MKDWallMoon_hr1.tex").GetWrapOrDefault();
            if(moon!=null) d.AddImage(moon.Handle,end-new Vector2(190,205)*scale,end);
            d.AddRect(p,end,0xffc7b791,5);
            d.AddLine(p+new Vector2(0,38)*scale,p+new Vector2(500,38)*scale,0xffc7b791);
            d.AddText(p+new Vector2(15,8)*scale,0xfff4f7ff,"輔助職業");
            ImGui.SetCursorScreenPos(p+new Vector2(458,5)*scale);
            if(ImGui.Button("X##close",new Vector2(30)*scale)) {CloseJobs();return;}
            int index=0;
            foreach(byte id in cfg.Order)
            {
                if(!jobs.TryGetValue(id,out var full)) continue;
                var (col,row,length)=IndependentRules.Grid(index++,jobs.Count);
                var center=p+new Vector2(250+(col-(length-1)*.5f)*84,70+row*93)*scale;
                var start=center-new Vector2(26.5f,0)*scale;
                var size=new Vector2(53)*scale;
                byte level=state->SupportJobLevels[id];
                ImGui.PushID(id);
                try
                {
                    ImGui.SetCursorScreenPos(start);
                    bool click=ImGui.InvisibleButton("##select",size);
                    bool hover=ImGui.IsItemHovered();
                    if(hover && dragAction==0) previewJob=id;
                    if(hover) ImGui.SetTooltip(full);
                    var uv=new Vector2(id%5,id/5);
                    var step=new Vector2(56f/atlas.Width,56f/atlas.Height);
                    d.AddImage(atlas.Handle,start,start+size,uv*step,(uv+Vector2.One)*step,level==0?0x74ffffffu:0xffffffffu);
                    if(id==current || hover) d.AddRect(start-Vector2.One,start+size+Vector2.One,id==current?0xff72eafa:0xfffaffff,5);
                    if(!shortNames.TryGetValue(id,out var label))
                        shortNames[id]=label=full.Replace("Phantom ","").Replace("サポート","").Replace("辅助","").Trim();
                    CenterLabel(center+new Vector2(0,52)*scale,label,level==0?0xffaaaaaa:0xffffffff,81*scale);
                    CenterLabel(center-new Vector2(0,18)*scale,level==0?"-":level.ToString(),0xff99eaff,60*scale);
                    if(click && level>0 && id!=current)
                    {
                        if(SwitchJob(id.ToString())) {CloseJobs();return;}
                        chat.PrintError("[Nexus HUD] 目前無法切換輔助職業。");
                    }
                }
                finally {ImGui.PopID();}
            }
            if(previewJob is >=0 and <24 && jobs.ContainsKey((byte)previewJob))
                JobActions((byte)previewJob,p+new Vector2(500,0)*scale,height,scale);
        }
        finally { ImGui.End(); }
    }

    private static void CenterLabel(Vector2 p,string text,uint color,float width)
    {
        var draw=ImGui.GetWindowDrawList();
        var measured=ImGui.CalcTextSize(text);
        float factor=Math.Min(1,width/Math.Max(1,measured.X));
        var at=p-new Vector2(measured.X*factor/2,0);
        draw.AddText(ImGui.GetFont(),ImGui.GetFontSize()*factor,at+Vector2.One,0xff100900,text);
        draw.AddText(ImGui.GetFont(),ImGui.GetFontSize()*factor,at,color,text);
    }

    private void JobActions(byte job,Vector2 p,float height,float scale)
    {
        if(!actionRows.TryGetValue(job,out var rows))
        {
            rows=[];
            foreach(var entry in data.GetExcelSheet<MKDSupportJob>().GetRow(job).Actions)
            {
                uint id=entry.Action.RowId;
                if(id==0 || data.GetExcelSheet<GameAction>().GetRowOrDefault(id) is not {} action) continue;
                rows.Add((id,action.Icon,action.Name.ExtractText()));
            }
            actionRows[job]=rows;
        }
        ImGui.SetCursorScreenPos(p+new Vector2(3)*scale);
        bool visible=ImGui.BeginChild("##actions",new Vector2(194,height-6)*scale,true);
        try
        {
            if(!visible) return;
            ImGui.TextWrapped(jobs[job]);
            ImGui.Separator();
            foreach(var item in rows)
            {
                ImGui.PushID((int)item.id);
                try
                {
                    var at=ImGui.GetCursorScreenPos();
                    var icon=textures.GetFromGameIcon(new GameIconLookup(item.icon)).GetWrapOrDefault();
                    ImGui.InvisibleButton("##drag",new Vector2(36)*scale);
                    if(icon!=null) ImGui.GetWindowDrawList().AddImage(icon.Handle,at,at+new Vector2(36)*scale);
                    if(cfg.DragActions && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) dragAction=item.id;
                    ImGui.SameLine();
                    ImGui.TextWrapped(item.name);
                }
                finally {ImGui.PopID();}
            }
        }
        finally {ImGui.EndChild();}
    }
}
