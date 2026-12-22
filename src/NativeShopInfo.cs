using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Gui.ContextMenu;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using System.Text;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private readonly Dictionary<uint,List<(uint currency,uint cost)>> prices=[];
    private const int Description=13, GroupSlot=5, DescriptionMask=2;
    private byte[]? originalDescription, renderedDescription;
    private bool addedGroup;
    private nint shopStrings,shopNumbers;
    private int tooltipDepth;
    private bool shopFailed;
    private static bool Payment(string line) => line.StartsWith("可換 ",StringComparison.Ordinal) ||
        line.StartsWith("任務可換 ",StringComparison.Ordinal) || line.StartsWith("交付可換 ",StringComparison.Ordinal);

    private string Summary(uint id)
    {
        var text=new StringBuilder();
        int count=0;
        if(shops.ContainsKey(id) && data.GetExcelSheet<Item>().GetRowOrDefault(id) is {} item)
        {
            text.Append("[取得來源]\n    Gil x").Append(item.PriceMid.ToString("N0"));
            var bag=InventoryManager.Instance();
            if(bag!=null) text.Append(" (持有 ").Append(bag->GetGil().ToString("N0")).Append(')');
            count++;
        }
        int destinations=0;
        if(exchange.TryGetValue(id,out var trades))
        {
            if(prices.TryGetValue(id,out var terms))
            {
                var inventory=InventoryManager.Instance();
                foreach(var term in terms)
                {
                    if(count==0) text.Append("[取得來源]");
                    if(count++>=5) {text.Append("\n    ...");break;}
                    text.Append("\n    ").Append(ItemName(term.currency)).Append(" x").Append(term.cost);
                    if(inventory!=null)
                    {
                        int have=inventory->GetInventoryItemCount(term.currency);
                        if(have>0) text.Append(" (持有 ").Append(have).Append(')');
                    }
                }
            }
            else
            {
                foreach(var line in trades.Select(t=>t.line).Where(x=>!Payment(x)).Distinct().Take(6))
                {
                    if(count==0) text.Append("[取得來源]");
                    if(count++>=5) {text.Append("\n    ...");break;}
                    text.Append("\n    ").Append(line);
                }
            }
            destinations=trades.Where(t=>Payment(t.line)).Select(t=>t.line).Distinct().Count();
        }
        if(destinations>0)
        {
            if(count>0) text.Append('\n');
            text.Append("[兌換用途] 可兌換 ").Append(destinations).Append(" 項");
        }
        return text.ToString();
    }

    internal void BeforeShop(AddonEvent type,AddonArgs args)
    {
        if(++tooltipDepth!=1 || !indexed || !Live(33) || disposed || shopFailed) return;
        try
        {
            var agent=AgentItemDetail.Instance();
            var stage=AtkStage.Instance();
            if(agent==null || stage==null || agent->ItemId is 0 or >=2000000 or (>=500000 and <1000000)) return;
            uint id=(uint)(agent->ItemId%500000);
            if(id==0 || (!shops.ContainsKey(id) && !exchange.ContainsKey(id))) return;
            var strings=stage->GetStringArrayData(StringArrayType.ItemDetail);
            var numbers=stage->GetNumberArrayData(NumberArrayType.ItemDetail);
            if(strings==null || strings->Size<=Description || strings->StringArray==null ||
               numbers==null || numbers->Size<=GroupSlot || numbers->IntArray==null) return;
            var summary=Summary(id);
            if(summary.Length==0) return;
            var slot=strings->StringArray[Description];
            var original=slot.Value==null ? Array.Empty<byte>() : slot.AsSpan().ToArray();
            if(original.Length>8192) return;
            bool wasHidden=(numbers->IntArray[GroupSlot]&DescriptionMask)==0;
            byte[] next=ShopNote.Append(original,summary,wasHidden);
            if(next.Length==0) return;
            shopStrings=(nint)strings;shopNumbers=(nint)numbers;
            originalDescription=original;
            renderedDescription=next;
            addedGroup=wasHidden;
            strings->SetValue(Description,next,true,true,true);
            numbers->IntArray[GroupSlot]|=DescriptionMask;
        }
        catch(Exception ex) {shopFailed=true;RestoreShop();log.Warning(ex,"Shop tooltip disabled");}
    }

    internal void AfterShop(AddonEvent type,AddonArgs args)
    {
        if(tooltipDepth>0 && --tooltipDepth==0) RestoreShop();
    }

    // Only revert our own bytes. Do not replace another plugin's tooltip or a recycled array.
    private void RestoreShop()
    {
        if(originalDescription is not {} previous || renderedDescription is not {} rendered) return;
        originalDescription=renderedDescription=null;
        var stage=AtkStage.Instance();
        if(stage==null) return;
        var strings=stage->GetStringArrayData(StringArrayType.ItemDetail);
        var numbers=stage->GetNumberArrayData(NumberArrayType.ItemDetail);
        if((nint)strings!=shopStrings || (nint)numbers!=shopNumbers || strings->Size<=Description ||
           numbers->Size<=GroupSlot || strings->StringArray==null || numbers->IntArray==null ||
           strings->StringArray[Description].Value==null || !strings->StringArray[Description].AsSpan().SequenceEqual(rendered)) return;
        strings->SetValue(Description,previous,true,true,true);
        if(addedGroup) numbers->IntArray[GroupSlot]&=~DescriptionMask;
    }

    private void ShopMenu(IMenuOpenedArgs args)
    {
        if(disposed || !indexed || !Live(33) || args.Target is not MenuTargetInventory target ||
            target.TargetItem is not {} item) return;
        uint id=item.ItemId%500000;
        if(id==0 || item.ItemId is >=2000000 or (>=500000 and <1000000)) return;
        exchange.TryGetValue(id,out var offers);
        if(shops.ContainsKey(id) || offers?.Any(x=>!Payment(x.line))==true)
            args.AddMenuItem(new MenuItem{Name="取得來源",IsSubmenu=true,OnClicked=a=>OfferMenu(a,id,false)});
        if(offers?.Any(x=>Payment(x.line))==true)
            args.AddMenuItem(new MenuItem{Name="兌換用途",IsSubmenu=true,OnClicked=a=>OfferMenu(a,id,true)});
    }
    private void OfferMenu(IMenuItemClickedArgs args,uint id,bool reverse)
    {
        if(disposed || !Live(33)) return;
        var entries=new List<IMenuItem>();
        var options=new List<(uint shop,string line)>();
        if(!reverse && shops.TryGetValue(id,out var stores) && data.GetExcelSheet<Item>().GetRowOrDefault(id) is {} row)
            foreach(var key in stores) options.Add((key,$"{row.PriceMid:N0} Gil"));
        if(exchange.TryGetValue(id,out var offers)) options.AddRange(offers.Where(x=>Payment(x.line)==reverse));
        var seen=new HashSet<string>();
        foreach(var offer in options)
        {
            if(!vendors.TryGetValue(offer.shop,out var sellers))
            {
                if(seen.Add(offer.line)) entries.Add(new MenuItem{Name=offer.line,IsEnabled=false});
                continue;
            }
            foreach(string seller in sellers)
            {
                string label=offer.line+"  "+seller;
                if(!seen.Add(label)) continue;
                if(!pins.TryGetValue(seller,out var pin))
                { entries.Add(new MenuItem{Name=label,IsEnabled=false});continue; }
                entries.Add(new MenuItem{Name=label,IsSubmenu=true,OnClicked=a=>a.OpenSubmenu(new IMenuItem[]{
                    new MenuItem{Name="地圖",OnClicked=_=>{if(!disposed && Live(33)) gui.OpenMapWithMapLink(pin.zone,pin.map,pin.pos);}},
                    new MenuItem{Name="傳送至所在地區 (消耗傳送費)",OnClicked=_=>{
                        if(disposed || !Live(33)) return;
                        if(destination!=0 || !Travel(pin.zone)) chat.PrintError("[Nexus HUD] 目前無法傳送至該區域。");
                    }}
                })});
            }
        }
        Page(args,entries,0);
    }
    private static void Page(IMenuItemClickedArgs args,List<IMenuItem> items,int offset)
    {
        if(offset>=items.Count) return;
        var page=items.GetRange(offset,Math.Min(10,items.Count-offset));
        if(offset>0) page.Add(new MenuItem{Name="上一頁",IsSubmenu=true,OnClicked=a=>Page(a,items,offset-10)});
        if(offset+10<items.Count) page.Add(new MenuItem{Name="下一頁",IsSubmenu=true,OnClicked=a=>Page(a,items,offset+10)});
        args.OpenSubmenu(page);
    }
}
