using System.Numerics;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private readonly Dictionary<uint,HashSet<uint>> shops=[];
    private readonly Dictionary<uint,List<string>> vendors=[];
    private readonly Dictionary<string,(uint zone,uint map,Vector3 pos)> pins=[];
    private readonly HashSet<uint> shopIds=[];
    private readonly Dictionary<uint,List<(uint shop,string line)>> exchange=[];
    private void IndexTrade(uint item,uint shop,string line)
    {
        if(item==0) return;
        if(!exchange.TryGetValue(item,out var list)) exchange[item]=list=[];
        if(!list.Contains((shop,line))) list.Add((shop,line));
    }
    private IEnumerator<int>? shopIndex;
    private bool indexed;
    private IEnumerable<int> BuildShops()
    {
        int i=0;
        foreach(var group in data.GetSubrowExcelSheet<GilShopItem>())
        {
            foreach(var entry in group)
            {
                uint item=entry.Item.RowId;
                if(item==0) continue;
                if(!shops.TryGetValue(item,out var ids)) shops[item]=ids=[];
                ids.Add(entry.RowId);shopIds.Add(entry.RowId);
            }
            if(++i%20==0) yield return i;
        }
        foreach(int step in ExtraShops()) yield return step;
        var tomes=new Dictionary<uint,uint>();
        foreach(var row in data.GetExcelSheet<TomestonesItem>())
            if(row.Tomestones.RowId!=0 && row.Item.RowId!=0) tomes.TryAdd(row.Tomestones.RowId,row.Item.RowId);
        foreach(var shop in data.GetExcelSheet<SpecialShop>())
        {
            shopIds.Add(shop.RowId);
            foreach(var offer in shop.Item)
            {
                if(++i%150==0) yield return i;
                if(offer.ReceiveItems[0].Item.RowId==0) continue;
                foreach(var result in offer.ReceiveItems)
                {
                    if(result.Item.RowId==0) continue;
                    var costs=new List<string>();
                    foreach(var pay in offer.ItemCosts)
                    {
                        uint currency=pay.ItemCost.RowId;
                        if(pay.CurrencyCost==0 || currency==0) continue;
                        if(currency<100) currency=shop.UseCurrencyType switch {
                            16=>Scrip(currency),8=>1u,4=>tomes.GetValueOrDefault(currency,currency),_=>currency};
                        if(currency==0){costs.Add($"代幣 x{pay.CurrencyCost}");continue;}
                        costs.Add($"{ItemName(currency)} x{pay.CurrencyCost}");
                        if(!prices.TryGetValue(result.Item.RowId,out var terms)) prices[result.Item.RowId]=terms=[];
                        if(!terms.Any(t=>t.currency==currency)) terms.Add((currency,(uint)pay.CurrencyCost));
                        IndexTrade(currency,shop.RowId,$"可換 {ItemName(result.Item.RowId)} x{result.ReceiveCount}");
                    }
                    if(costs.Count>0) IndexTrade(result.Item.RowId,shop.RowId,"需要 "+string.Join(" + ",costs));
                }
            }
        }
        var locations=new Dictionary<uint,(string label,uint zone,uint map,Vector3 pos)>();
        foreach(var level in data.GetExcelSheet<Level>())
        {
            if(++i%500==0) yield return i;
            if(level.Type!=8 || level.Object.RowId==0 || locations.ContainsKey(level.Object.RowId) ||
               level.Territory.ValueNullable is not {} zone || (level.Map.ValueNullable ?? zone.Map.ValueNullable) is not {} map || map.SizeFactor==0) continue;
            float scale=map.SizeFactor/100f;
            float Map(float n)=>1+41/scale*((n*scale+1024)/2048);
            locations[level.Object.RowId]=($"{zone.PlaceName.Value.Name.ExtractText()} ({Map(level.X+map.OffsetX):F1}, {Map(level.Z+map.OffsetY):F1})",zone.RowId,map.RowId,new(level.X,level.Y,level.Z));
        }
        foreach(int step in SceneLocations(locations)) yield return step;
        var topics=new Dictionary<uint,List<uint>>();
        void Connect(uint parent,uint child)
        {
            if(parent==0 || child==0 || parent==child) return;
            if(!topics.TryGetValue(parent,out var ids)) topics[parent]=ids=[];
            if(!ids.Contains(child)) ids.Add(child);
        }
        foreach(var talk in data.GetExcelSheet<CustomTalk>())
        {
            if(++i%25==0) yield return i;
            if(shopIds.Contains(talk.SpecialLinks.RowId)) Connect(talk.RowId,talk.SpecialLinks.RowId);
            foreach(var command in talk.Script)
                if(shopIds.Contains(command.ScriptArg) &&
                   command.ScriptInstruction.ExtractText().Contains("SHOP",StringComparison.OrdinalIgnoreCase))
                    Connect(talk.RowId,command.ScriptArg);
        }
        foreach(var row in data.GetExcelSheet<TopicSelect>())
            foreach(var shop in row.Shop) Connect(row.RowId,shop.RowId);
        foreach(var row in data.GetExcelSheet<PreHandler>()) Connect(row.RowId,row.Target.RowId);
        foreach(var row in data.GetExcelSheet<FateShop>())
            foreach(var shop in row.SpecialShop) Connect(row.RowId,shop.RowId);
        foreach(var row in data.GetExcelSheet<InclusionShop>())
        {
            foreach(var category in row.Category)
            {
                if(category.RowId==0 || category.ValueNullable is not {} cat) continue;
                foreach(var entry in cat.InclusionShopSeries.Value) Connect(row.RowId,entry.SpecialShop.RowId);
            }
            yield return i;
        }
        var names=data.GetExcelSheet<ENpcResident>();
        foreach(var npc in data.GetExcelSheet<ENpcBase>())
        {
            foreach(var link in npc.ENpcData)
                if(shopIds.Contains(link.RowId) || topics.ContainsKey(link.RowId)) AddVendor(link.RowId);
            if(ScriptStores.TryGetValue(npc.RowId,out var extra)) foreach(uint store in extra) AddVendor(store);
            if(shopIds.Contains(npc.RowId)) AddVendor(npc.RowId);
            void AddVendor(uint store)
            {
                var name=names.GetRowOrDefault(npc.RowId)?.Singular.ExtractText();
                if(string.IsNullOrEmpty(name)) return;
                if(locations.TryGetValue(npc.RowId,out var place))
                {
                    name+=" "+place.label;
                    pins[name]=(place.zone,place.map,place.pos);
                }
                foreach(var key in IndependentRules.ResolveStores(store,topics,shopIds))
                {
                    if(!vendors.TryGetValue(key,out var list)) vendors[key]=list=[];
                    if(!list.Contains(name)) list.Add(name);
                }
            }
            if(++i%150==0) yield return i;
        }
    }
    private void AdvanceShopIndex()
    {
        if(!indexed)
        {
            shopIndex??=BuildShops().GetEnumerator();
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            while(shopIndex.MoveNext())
                if(shopIndex.Current<0 || System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds>=0.35) return;
            shopIndex.Dispose();shopIndex=null;indexed=true;
        }
    }
}
