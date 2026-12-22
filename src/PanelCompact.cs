using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed partial class SettingsUi
{
    private bool compactDetail;
    private int compactGroup = -2;
    private static string TabName(int i) => i switch
    {
        -2 => "全部", -1 => "收藏", _ => FeatureCategories.All[i].Name
    };

    private void ViewBar(GlassPanel glass)
    {
        float side = ImGui.GetFrameHeight(), gap = ImGui.GetStyle().ItemSpacing.X;
        float width = ImGui.GetContentRegionAvail().X;
        bool compact = c.Panel.CompactView;
        bool wide = width > 13 * side;
        if (compact && compactDetail)
        {
            if (ImGui.Button("返回列表")) compactDetail = false;
            ImGui.SameLine();
        }
        else if (compact)
        {
            if (ImGui.Button("外觀")) ImGui.OpenPopup("##appearance");
            DrawAppearance();
            if (wide)
            {
                ImGui.SameLine();
                ImGui.SetCursorPosX(ImGui.GetCursorPosX()+Math.Max(0,ImGui.GetContentRegionAvail().X-.6f*width));
                SearchBar(glass,side,2);
            }
            ImGui.SameLine();
        }
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("完整檢視");
            ImGui.SameLine();
        }
        ImGui.SetCursorPosX(ImGui.GetCursorPosX()+Math.Max(0,ImGui.GetContentRegionAvail().X-2*side-gap));
        for (int i=0;i<2;i++)
        {
            if (i==1) ImGui.SameLine();
            bool active = compact == (i==1);
            var p = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton(i==0 ? "##fullView" : "##compactView",new Vector2(side)) && !active)
            {
                c.Panel.CompactView = i==1;
                compactDetail=false;
                resetList=true;
                changed();
            }
            bool hover=ImGui.IsItemHovered();
            Plate(p,new Vector2(side),glass,active,hover,false);
            Icon(i==0 ? "\uf009" : "\uf03a",p+new Vector2(side/2),active ? Ink(glass.Accent) : ImGui.GetColorU32(ImGuiCol.Text));
            if (hover) ImGui.SetTooltip(i==0 ? "切換至完整檢視" : "切換至精簡檢視");
        }
    }

    private void CompactGrid(GlassPanel glass)
    {
        float width=ImGui.GetContentRegionAvail().X, side=ImGui.GetFrameHeight();
        float h=ImGui.GetTextLineHeight(), gap=ImGui.GetStyle().ItemSpacing.X;
        if (width<=13*side) SearchBar(glass,side);
        float needed=0;
        for(int i=-2;i<FeatureCategories.All.Count;i++)
            needed+=ImGui.CalcTextSize(TabName(i)).X+2*ImGui.GetStyle().FramePadding.X+gap;
        bool narrow=needed>width;
        if(narrow) ImGui.SetNextItemWidth(-1);
        if(!narrow || ImGui.BeginCombo("##compactCategories",TabName(compactGroup)))
        {
            try
            {
                for(int i=-2;i<FeatureCategories.All.Count;i++)
                {
                    if(!narrow && i!=-2) ImGui.SameLine();
                    bool active=compactGroup==i;
                    if(active && !narrow) ImGui.PushStyleColor(ImGuiCol.Button,Ink(glass.Accent,.36f));
                    bool hit;
                    try { hit=narrow ? ImGui.Selectable(TabName(i),active) : ImGui.Button(TabName(i)); }
                    finally { if(active && !narrow) ImGui.PopStyleColor(); }
                    if(hit) { compactGroup=i; resetList=true; }
                }
            }
            finally { if(narrow) ImGui.EndCombo(); }
        }
        bool visible=ImGui.BeginChild("compactModules",Vector2.Zero,false);
        try
        {
            if(!visible) return;
            if(resetList) { ImGui.SetScrollY(0); resetList=false; }
            int count=Collect(true);
            if(count==0) ImGui.TextWrapped("找不到符合的功能");
            width=ImGui.GetContentRegionAvail().X;
            int cols=PanelIndex.Columns(width,h,gap);
            var size=new Vector2(Math.Max(1,(width-(cols-1)*gap)/cols),Math.Max(2.55f*h,side+6));
            for(int j=0;j<count;j++)
            {
                if(j%cols!=0) ImGui.SameLine();
                CompactCard(results[j],size,glass);
            }
        }
        finally { ImGui.EndChild(); }
    }

    private void CompactCard(int id,Vector2 size,GlassPanel glass)
    {
        var p=ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        if(!ImGui.IsItemVisible()) return;
        float h=ImGui.GetTextLineHeight(), side=ImGui.GetFrameHeight();
        float right=size.X-.5f*h;
        if(id!=FeatureCategories.FateDependencies) right-=Math.Max(2.3f*h,side+.3f*h);
        var origin=p+new Vector2(0,(size.Y-side)/2);
        ImGui.PushID(id);
        try
        {
            ImGui.SetCursorScreenPos(p);
            if(ImGui.InvisibleButton("##settings",new Vector2(Math.Max(1,right),size.Y)))
            {
                SelectPage(id);
                compactDetail=true;
                lastPage=-1;
            }
            bool hover=ImGui.IsItemHovered();
            Plate(p,size,glass,false,hover,false);
            if(hover) ImGui.SetTooltip(labels[id]+" / "+Subtitles[id]);
            var draw=ImGui.GetWindowDrawList();
            draw.PushClipRect(p,p+new Vector2(Math.Max(1,right-1.6f*h),size.Y),true);
            try { draw.AddText(p+new Vector2(.55f*h,(size.Y-h)/2),ImGui.GetColorU32(ImGuiCol.Text),Subtitles[id]); }
            finally { draw.PopClipRect(); }
            Icon("\uf013",p+new Vector2(right-.8f*h,size.Y/2),hover ? Ink(glass.Accent) : ImGui.GetColorU32(ImGuiCol.TextDisabled));
            ImGui.SetCursorScreenPos(origin+new Vector2(right+.2f*h,0));
            DrawToggle(id,EnabledForList(id),glass);
        }
        finally { ImGui.PopID(); }
        ImGui.SetCursorScreenPos(p);
        ImGui.Dummy(size);
    }
}
