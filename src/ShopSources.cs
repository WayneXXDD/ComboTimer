using Lumina.Excel.Sheets;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using System.Numerics;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private readonly CancellationTokenSource shopStop=new();
    private static uint Scrip(uint id)=>id switch {1=>28,2=>33913,4=>33914,6=>41784,7=>41785,_=>0};
    // Shops exposed only through NPC scripts, without a direct ENpcData link.
    private static readonly Dictionary<uint,uint[]> ScriptStores=new(){
        [1027998]=[1769957],[1027538]=[1769958],[1027385]=[1769959],[1027497]=[1769960],
        [1027892]=[1769961],[1027665]=[1769962],[1027709]=[1769963],[1027766]=[1769964],
        [1043463]=[1770601,1770659,1770660,1770602,1770603,1770723,1770734],
        [1018655]=[1769743,1769744,1770537],[1016289]=[1769635],
        [1025047]=Enumerable.Range(1769820,15).Select(x=>(uint)x).ToArray(),
        [1025763]=[262919],[1027123]=[1769934,1769935],[1027124]=[1769937],[1033921]=[1770282]
    };
    private IEnumerable<int> QuestExchanges()
    {
        foreach(var group in data.GetSubrowExcelSheet<QuestClassJobReward>())
        {
            uint npc=group.RowId switch {>=3 and <=10=>1016135,12=>1032903,13 or 17 or 18 or 20 or 21 or 22=>1032905,
                14 or 15 or 19=>1035012,_=>0};
            if(npc==0) continue;
            shopIds.Add(npc);
            (uint id,int qty)[] extras=group.RowId switch {
                3=>[(13575,1),(13576,1)],5=>[(13577,1),(13578,1),(13579,1),(13580,1)],
                6=>[(14899,5)],7=>[(15840,60),(15841,60)],8=>[(16064,50)],9=>[(16932,1)],10=>[(16934,1)],
                12 or 13=>[(30273,4)],17=>[(31573,20),(31574,20),(31575,20)],18=>[(31576,6)],
                20=>[(32956,15)],21=>[(32959,15)],22=>[(33767,15)],_=>[]};
            foreach(var row in group)
            {
                var costs=extras.ToList();
                for(int j=0;j<row.RequiredItem.Count;j++)
                    if(row.RequiredItem[j].RowId is >0 and var id && !costs.Any(c=>c.id==id))
                        costs.Add((id,row.RequiredAmount[j]));
                foreach(var result in row.RewardItem)
                {
                    if(result.RowId==0) continue;
                    IndexTrade(result.RowId,npc,costs.Count==0?"任務獎勵":"任務交換 "+string.Join(" + ",costs.Select(c=>$"{ItemName(c.id)} x{c.qty}")));
                    foreach(var c in costs) IndexTrade(c.id,npc,"任務可換 "+ItemName(result.RowId));
                }
            }
            yield return 0;
        }
    }
    private IEnumerable<int> ExtraShops()
    {
        foreach(int step in QuestExchanges()) yield return step;
        foreach(var group in data.GetSubrowExcelSheet<DisposalShopItem>())
        {
            shopIds.Add(group.RowId);
            foreach(var trade in group)
            {
                if(trade.ItemDisposed.RowId==0 || trade.ItemReceived.RowId==0 || trade.QuantityReceived==0) continue;
                IndexTrade(trade.ItemDisposed.RowId,group.RowId,$"可換 {ItemName(trade.ItemReceived.RowId)} x{trade.QuantityReceived}");
                IndexTrade(trade.ItemReceived.RowId,group.RowId,$"交付 {ItemName(trade.ItemDisposed.RowId)}");
                yield return 0;
            }
        }
        var companies=data.GetExcelSheet<GCShop>().Where(x=>x.GrandCompany.RowId!=0)
            .ToDictionary(x=>x.GrandCompany.RowId,x=>x.RowId);
        var categories=data.GetExcelSheet<GCScripShopCategory>();
        foreach(var group in data.GetSubrowExcelSheet<GCScripShopItem>())
        {
            if(categories.GetRowOrDefault(group.RowId) is not {} cat ||
                !companies.TryGetValue(cat.GrandCompany.RowId,out uint shop)) continue;
            shopIds.Add(shop);
            foreach(var offer in group)
                IndexTrade(offer.Item.RowId,shop,$"需要 {offer.CostGCSeals} 軍票");
            yield return 0;
        }
        foreach(var shop in data.GetExcelSheet<FccShop>())
        {
            shopIds.Add(shop.RowId);
            foreach(var offer in shop.ItemData)
                if(offer.Item.RowId!=0) IndexTrade(offer.Item.RowId,shop.RowId,$"需要 {offer.Cost} 部隊點數");
            yield return 0;
        }
        var items=data.GetExcelSheet<CollectablesShopRewardItem>();
        foreach(var shop in data.GetExcelSheet<CollectablesShop>())
        {
            shopIds.Add(shop.RowId);
            foreach(var group in shop.ShopItems)
            {
                if(group.RowId==0 || !group.IsValid) continue;
                foreach(var offer in group.Value)
                {
                    var source=offer.Item.RowId;
                    var reward=offer.CollectablesShopRewardScrip;
                    if(source==0 || reward.RowId==0) continue;
                    if(shop.RewardType==2 && items.GetRowOrDefault(reward.RowId) is {} item)
                    {
                        IndexTrade(source,shop.RowId,$"交付可換 {ItemName(item.Item.RowId)}");
                        IndexTrade(item.Item.RowId,shop.RowId,$"交付收藏品 {ItemName(source)}");
                    }
                    else if(shop.RewardType==1 && reward.ValueNullable is {} pay && Scrip(pay.Currency) is >0 and var currency)
                        IndexTrade(source,shop.RowId,$"交付可換 {ItemName(currency)} x{pay.LowReward} - {pay.HighReward}");
                }
                yield return 0;
            }
        }
    }
    private IEnumerable<int> SceneLocations(Dictionary<uint,(string label,uint zone,uint map,Vector3 pos)> locations)
    {
        var names=data.GetExcelSheet<ENpcResident>();
        var maps=data.GetExcelSheet<Map>().Where(m=>m.SizeFactor!=0)
            .GroupBy(m=>(m.TerritoryType.RowId,(int)m.MapIndex)).ToDictionary(g=>g.Key,g=>g.First());
        var seen=new HashSet<string>();
        foreach(var zone in data.GetExcelSheet<TerritoryType>())
        {
            if(zone.Map.RowId==0 || zone.TerritoryIntendedUse.RowId is not (0 or 1 or 13 or 14 or 20 or 21 or 23 or 30 or 41 or 47 or 48 or 49 or 60 or 63) && zone.RowId is not (1278 or 1252 or 1346 or 1237 or 1291 or 1310 or 1319)) continue;
            var bg=zone.Bg.ExtractText();
            int end=bg.IndexOf("/level/",StringComparison.Ordinal);
            if(end<=0 || !seen.Add(bg[..end])) continue;
            var task=data.GetFileAsync<LgbFile>("bg/"+bg[..end]+"/level/planevent.lgb",shopStop.Token);
            while(!task.IsCompleted) yield return -1;
            if(!task.IsCompletedSuccessfully){_=task.Exception;continue;}
            if(task.Result is not {} file) continue;
            foreach(var layer in file.Layers)
            {
                foreach(var obj in layer.InstanceObjects)
                {
                    if(obj.Object is not LayerCommon.ENPCInstanceObject npc) continue;
                    uint id=npc.ParentData.ParentData.BaseId;
                    if(id==0 || locations.ContainsKey(id) || names.GetRowOrDefault(id) is not {} resident) continue;
                    if(!maps.TryGetValue((zone.RowId,resident.Map),out var map) && zone.Map.ValueNullable is {} fallback) map=fallback;
                    if(map.RowId==0 || map.SizeFactor==0) continue;
                    var pos=obj.Transform.Translation;
                    float scale=map.SizeFactor/100f;
                    float MapCoord(float n)=>1+41/scale*((n*scale+1024)/2048);
                    locations[id]=($"{zone.PlaceName.Value.Name.ExtractText()} ({MapCoord(pos.X+map.OffsetX):F1}, {MapCoord(pos.Z+map.OffsetY):F1})",
                        zone.RowId,map.RowId,new(pos.X,pos.Y,pos.Z));
                }
                yield return 0;
            }
        }
    }
}
