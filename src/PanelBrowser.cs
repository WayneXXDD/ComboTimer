using System.Numerics;
using Dalamud.Interface;
using Dalamud.Bindings.ImGui;

namespace WayneComboTimer;

internal sealed partial class SettingsUi
{
    private int categoryId;
    private readonly int[] results = new int[Count];
    private static readonly string[] Totals = Enumerable.Range(0, Count + 1).Select(i => i.ToString()).ToArray();
    private static readonly string[] Subtitles = [
        "連段倒數","敵對列表血量","敵對列表減益","距離顯示","個人減益放大","幀率顯示","延遲顯示","模組縮放","移動速度","",
        "染色預覽放大","輸入法放大","自動修理","自動跳過對話","自動跳過動畫","招募單頁數量","移除黑屏",
        "移除詠唱減速","釣魚動畫","即刻衝刺","即刻返回","無視碰撞","即刻傳送","鏡頭視距",
        "自動完成 FATE","前置插件","自動續餵野菜","自動拒絕交易","進入並退出副本","快速切換分流","自動召喚戰鬥陸行鳥","自動交付",
        "","物品商店資訊","自動丟棄物品","取出未用裝備","管理投影台"
    ];
    private static readonly string[] Categories = ["\uf0e7","\uf2d0","\uf108","\uf021","\uf466","\uf05b","\uf023"];
    private static readonly string[] Glyphs = [
        "\uf0e7","\uf004","\uf071","\uf545","\uf140","\uf108","\uf012","\uf1b2","\uf70c","",
        "\uf1fc","\uf11c","\uf0ad","\uf075","\uf008","\uf0c0","\uf06e","\uf0d0","\uf578","\uf70c","\uf015","\uf52b","\uf124","\uf030",
        "\uf05b","\uf0c1","\uf06c","\uf05e","\uf52b","\uf362","\uf1b0","\uf4c4","","\uf07a","\uf1f8","\uf466","\uf553"
    ];

    private static void Icon(string glyph, Vector2 center, uint ink)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        try { ImGui.GetWindowDrawList().AddText(center - ImGui.CalcTextSize(glyph) / 2, ink, glyph); }
        finally { ImGui.PopFont(); }
    }

    private static uint Ink(Vector4 color, float alpha = 1) => ImGui.GetColorU32(color with { W = alpha });
    private static void Plate(Vector2 p, Vector2 size, GlassPanel glass, bool active, bool hover, bool rail)
    {
        var d = ImGui.GetWindowDrawList();
        var a = glass.Accent;
        float r = Math.Min(11, size.Y * .26f);
        var q = p + size;
        if (active && rail) d.AddRect(p - Vector2.One, q + Vector2.One, Ink(a, .22f), r+1);
        d.AddRectFilled(p, q, active ? Ink(a, rail ? .45f : .115f)
            : hover ? Ink(a,.09f) : Ink(Vector4.One,.035f), r);
        if (glass.Active && size.X > r * 2)
        {
            uint gleam = Ink(active ? a : Vector4.One, active && rail ? .4f : .07f);
            d.AddRectFilledMultiColor(p + new Vector2(r,1), new(q.X-r,p.Y+size.Y*.55f), gleam, gleam, 0, 0);
            d.AddLine(p + new Vector2(r,1), new(q.X-r,p.Y+1), Ink(Vector4.One, active ? .42f : .09f));
        }
        d.AddRect(p, q, active ? Ink(a,.96f) : Ink(Vector4.One,hover ? .32f : .15f),r);
    }

    private string GroupName => categoryId < 0 ? "Favorites" : FeatureCategories.All[categoryId].Name;
    private void ChooseGroup(int id)
    {
        categoryId = id;
        Filter("");
        if (id >= 0) selected = FeatureCategories.All[id].Features[0];
        else if (!c.Panel.Starred(selected))
            for (int i = 0; i < Count; i++)
                if (labels[i] != null && c.Panel.Starred(i)) { selected = i; break; }
    }

    private bool RailItem(string label, string icon, bool active, GlassPanel glass)
    {
        float h = ImGui.GetTextLineHeight();
        var p = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X), 2.12f*h);
        bool hit = ImGui.InvisibleButton(label, size);
        if (ImGui.IsItemVisible())
        {
            if (active || ImGui.IsItemHovered()) Plate(p,size,glass,active,true,true);
            uint ink = ImGui.GetColorU32(ImGuiCol.Text);
            Icon(icon,p + new Vector2(h*1.1f,size.Y/2),ink);
            ImGui.GetWindowDrawList().AddText(p + new Vector2(2.2f*h,(size.Y-h)/2),ink,label);
        }
        return hit;
    }

    private bool DrawSidebar(float scale, GlassPanel glass)
    {
        float unit = Math.Max(scale, ImGui.GetTextLineHeight()/17f);
        var (rail,width) = PanelIndex.Widths(ImGui.GetContentRegionAvail().X,unit);
        if (rail > 0)
        {
            bool visible = ImGui.BeginChild("categories", new Vector2(rail,0),true);
            try
            {
                if (visible)
                {
                    if (RailItem("Favorites","\uf005",categoryId < 0,glass)) ChooseGroup(-1);
                    ImGui.Separator();
                    for (int i=0; i<FeatureCategories.All.Count; i++)
                        if (RailItem(FeatureCategories.All[i].Name,Categories[i],categoryId==i,glass)) ChooseGroup(i);
                    float pad = ImGui.GetContentRegionAvail().Y - 3.25f * ImGui.GetTextLineHeight();
                    if (pad>0) ImGui.Dummy(new Vector2(1,pad));
                    ImGui.Separator();
                    if (RailItem("Settings","\uf013",false,glass)) ImGui.OpenPopup("##appearance");
                    DrawAppearance();
                }
            }
            finally { ImGui.EndChild(); }
            ImGui.SameLine();
        }
        else
        {
            if (width == 0)
            {
                if (ImGui.Button(showList ? "返回" : "功能")) showList = !showList;
                ImGui.SameLine();
            }
            if (ImGui.Button("Settings")) ImGui.OpenPopup("##appearance");
            DrawAppearance();
            if (width == 0 && !showList) return true;
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##group", GroupName))
            {
                try
                {
                    if (ImGui.Selectable("Favorites",categoryId<0)) ChooseGroup(-1);
                    for(int i=0;i<FeatureCategories.All.Count;i++)
                        if(ImGui.Selectable(FeatureCategories.All[i].Name,categoryId==i)) ChooseGroup(i);
                }
                finally { ImGui.EndCombo(); }
            }
        }
        bool list = ImGui.BeginChild("navigation",new Vector2(width,0),true);
        try { if (list) Browser(glass); }
        finally { ImGui.EndChild(); }
        if (width > 0) ImGui.SameLine();
        return width > 0;
    }

    private int Collect(bool compact = false)
    {
        int count=0;
        for (int i=0; i<FeatureCategories.All.Count; i++)
        {
            if (compact ? compactGroup >= 0 && compactGroup != i : !searching && categoryId>=0 && categoryId!=i) continue;
            var ids=FeatureCategories.All[i].Features;
            for (int j=0;j<ids.Count;j++)
            {
                int id=ids[j];
                if (searching && !matches[id]) continue;
                if ((compact ? compactGroup == -1 : !searching && categoryId < 0) && !c.Panel.Starred(id)) continue;
                if (!enabledOnly || EnabledForList(id)) results[count++]=id;
            }
        }
        return count;
    }

    private void Browser(GlassPanel glass)
    {
        float h=ImGui.GetTextLineHeight();
        var p=ImGui.GetCursorScreenPos();
        float w=ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(searching ? "搜尋結果" : GroupName);
        var badge=p+new Vector2(w-2*h,0);
        float side=ImGui.GetFrameHeight();
        SearchBar(glass,side);
        ImGui.Spacing();
        int count=Collect();
        Plate(badge,new Vector2(2*h,ImGui.GetFrameHeight()),glass,false,false,false);
        ImGui.GetWindowDrawList().AddText(badge+new Vector2(h-ImGui.CalcTextSize(Totals[count]).X/2,ImGui.GetStyle().FramePadding.Y),ImGui.GetColorU32(ImGuiCol.Text),Totals[count]);
        bool rows=ImGui.BeginChild("modules",Vector2.Zero,false);
        try
        {
            if (!rows) return;
            if(resetList) { ImGui.SetScrollY(0); resetList=false; }
            if(count==0) ImGui.TextWrapped(categoryId<0 && !searching && !enabledOnly ? "點選功能卡片上的星號加入收藏" : "找不到符合的功能");
            for(int j=0;j<count;j++) Card(results[j],glass,false);
        }
        finally { ImGui.EndChild(); }
    }

    private void DetailHeader(GlassPanel glass)
    {
        Card(selected,glass,true);
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void Card(int id, GlassPanel glass, bool detail)
    {
        float h=ImGui.GetTextLineHeight();
        var p=ImGui.GetCursorScreenPos();
        float w=Math.Max(1,ImGui.GetContentRegionAvail().X);
        var size=new Vector2(w, h*(detail ? 3.55f : 5.25f));
        ImGui.Dummy(size);
        if (!ImGui.IsItemVisible()) { ImGui.Spacing(); return; }
        var next=ImGui.GetCursorScreenPos();
        ImGui.PushID(id);
        try
        {
            var draw=ImGui.GetWindowDrawList();
            float right=w-2.85f*h;
            bool active=selected==id;
            if (!detail)
            {
                ImGui.SetCursorScreenPos(p);
                if (ImGui.InvisibleButton("##open",new Vector2(Math.Max(1,right),3.2f*h)))
                { selected=id; showList=false; active=true; }
                Plate(p,size,glass,active,ImGui.IsItemHovered(),false);
                if (ImGui.IsItemHovered() && ImGui.CalcTextSize(labels[id]).X > right-3.65f*h)
                    ImGui.SetTooltip(labels[id]);
            }
            float x=right > 3.65f*h + ImGui.CalcTextSize(labels[id]).X ? (detail ? 4.1f : 3.65f)*h : .45f*h;
            if (x>h)
            {
                float tile=h*(detail ? 3 : 2.55f);
                var corner=p+new Vector2(.5f*h,detail ? .2f*h : .58f*h);
                draw.AddRectFilled(corner,corner+new Vector2(tile),Ink(glass.Accent,.13f),8);
                draw.AddRect(corner,corner+new Vector2(tile),Ink(glass.Accent,.35f),8);
                Icon(Glyphs[id],corner+new Vector2(tile/2),Ink(glass.Accent));
            }
            var text=p+new Vector2(x,.48f*h);
            draw.PushClipRect(p,p+new Vector2(Math.Max(1,right),size.Y),true);
            try
            {
                draw.AddText(text,active && !detail ? Ink(glass.Accent) : ImGui.GetColorU32(ImGuiCol.Text),labels[id]);
                draw.AddText(text+new Vector2(0,1.35f*h),ImGui.GetColorU32(ImGuiCol.TextDisabled),Subtitles[id]);
            }
            finally { draw.PopClipRect(); }
            if (!detail)
            {
                var star=p+new Vector2(x,3.23f*h);
                ImGui.SetCursorScreenPos(star);
                if(ImGui.InvisibleButton("##favorite",new Vector2(1.6f*h)))
                { c.Panel.ToggleStar(id); changed(); }
                bool saved=c.Panel.Starred(id);
                Icon("\uf005",star+new Vector2(.8f*h),saved ? Ink(glass.Accent) : ImGui.GetColorU32(ImGuiCol.TextDisabled));
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(saved ? "取消收藏" : "加入收藏");
            }
            ImGui.SetCursorScreenPos(p+new Vector2(Math.Max(0,w-2.5f*h),(size.Y-ImGui.GetFrameHeight())/2));
            DrawToggle(id,EnabledForList(id),glass,detail);
        }
        finally { ImGui.PopID(); ImGui.SetCursorScreenPos(next); ImGui.Spacing(); }
    }

    private void SearchBar(GlassPanel glass, float side, int reserve = 0)
    {
        bool clear=query.Length>0;
        ImGui.SetNextItemWidth(-((reserve + (clear ? 2 : 1))*(side+ImGui.GetStyle().ItemSpacing.X)));
        var searchOrigin = ImGui.GetCursorScreenPos();
        if (ImGui.InputTextWithHint("##filter","       搜尋功能",ref query,96)) { Filter(query); }
        if (query.Length==0 && !ImGui.IsItemActive())
            Icon("\uf002",searchOrigin + new Vector2(side/2),ImGui.GetColorU32(ImGuiCol.TextDisabled));
        if (clear)
        {
            ImGui.SameLine();
            if (ImGui.Button("X##clear",new Vector2(side))) { Filter(""); }
        }
        ImGui.SameLine();
        var filter=ImGui.GetCursorScreenPos();
        if(ImGui.InvisibleButton("##activeOnly",new Vector2(side))) { enabledOnly=!enabledOnly; resetList=true; }
        Icon("\uf0b0",filter+new Vector2(side/2),enabledOnly ? Ink(glass.Accent) : ImGui.GetColorU32(ImGuiCol.TextDisabled));
        if(ImGui.IsItemHovered()) ImGui.SetTooltip("只看已啟用");
    }
}
