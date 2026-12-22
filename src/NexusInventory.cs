using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private static readonly InventoryType[] Bags=[InventoryType.Inventory1,InventoryType.Inventory2,InventoryType.Inventory3,InventoryType.Inventory4];
    private static readonly InventoryType[] Armour=[InventoryType.ArmoryMainHand,InventoryType.ArmoryOffHand,
        InventoryType.ArmoryHead,InventoryType.ArmoryBody,InventoryType.ArmoryHands,InventoryType.ArmoryLegs,InventoryType.ArmoryFeets,
        InventoryType.ArmoryEar,InventoryType.ArmoryNeck,InventoryType.ArmoryWrist,InventoryType.ArmoryRings];
    private readonly record struct Slot(InventoryType Bag,ushort Index,uint Item,int Count,int Flags);
    private readonly Queue<Slot> plan=new();
    private int batch,addId,filter;
    private bool running;
    private long due,lastInventoryPage;
    private ulong owner;
    private Slot? pending;
    private uint[]? imported;
    private string inventoryMessage="";
    private void ClearBatch()
    {
        plan.Clear();batch=0;running=false;pending=null;
    }
    private static HashSet<uint>? Protected()
    {
        var sets=RaptureGearsetModule.Instance();
        if(sets==null) return null;
        var used=new HashSet<uint>();
        foreach(ref var set in sets->Entries)
            foreach(ref var gear in set.Items)
                if(gear.ItemId!=0) used.Add(gear.ItemId%1000000);
        return used;
    }
    private bool CanManage(int id) => Live(id) && Available && !Combat && !Loading &&
        !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.TradeOpen] &&
        (id==36 ? Visible("MiragePrismPrismBox") : Visible("Inventory") || Visible("InventoryLarge") || Visible("InventoryExpansion") || Visible("ArmouryBoard"));
    private bool ReadSlot(InventoryType bag,ushort i,out Slot result,out bool plain)
    {
        result=default;plain=false;
        var inv=InventoryManager.Instance();
        if(inv==null) return false;
        var c=inv->GetInventoryContainer(bag);
        if(c==null || !c->IsLoaded || i>=c->Size) return false;
        var item=c->GetInventorySlot(i);
        if(item==null || item->IsSymbolic) return false;
        result=new(bag,i,item->ItemId,item->Quantity,(int)item->Flags);
        plain=item->Flags==0 && item->GetMateriaCount()==0 && item->GlamourId==0 && item->Stains[0]==0 && item->Stains[1]==0;
        return true;
    }
    private bool Eligible(int id,Slot slot,bool plain,HashSet<uint> used)
    {
        if(slot.Item==0 || slot.Count<1 || used.Contains(slot.Item)) return false;
        if(id==35) return Armour.Contains(slot.Bag);
        if(!Bags.Contains(slot.Bag) || !IndependentRules.CanDiscard(slot.Item,plain,false,cfg.Discard)) return false;
        return data.GetExcelSheet<Item>().GetRowOrDefault(slot.Item) is {} row && !row.IsCollectable && row.EquipSlotCategory.RowId==0;
    }
    private Slot? Empty()
    {
        foreach(var bag in Bags)
            for(ushort i=0;i<35;i++)
                if(ReadSlot(bag,i,out var slot,out _) && slot.Item==0) return slot;
        return null;
    }
    private void Prepare(int id)
    {
        ClearBatch();
        inventoryMessage="請先開啟背包或投影台並啟用功能。";
        if(!CanManage(id) || objects.LocalPlayer is not {} me || Protected() is not {} used) return;
        lastInventoryPage=Environment.TickCount64;
        owner=me.GameObjectId;
        territory=client.TerritoryType;
        batch=id;
        if(id==36) Dresser();
        else foreach(var bag in id==35?Armour:Bags)
            for(ushort i=0;i<256 && ReadSlot(bag,i,out var slot,out var plain);i++)
                if(Eligible(id,slot,plain,used)) plan.Enqueue(slot);
        inventoryMessage=$"符合條件 {plan.Count} 格。";
    }
    private void Dresser()
    {
        var m=MirageManager.Instance();
        if(m==null || !m->PrismBoxLoaded) return;
        if(filter==3){PrepareSets(m);return;}
        var cabinet=data.GetExcelSheet<Cabinet>().Select(row=>row.Item.RowId).ToHashSet();
        var seen=new HashSet<uint>();
        var models=new HashSet<(ulong,ulong,uint)>();
        for(ushort i=0;i<m->PrismBoxItemIds.Length;i++)
        {
            uint item=m->PrismBoxItemIds[i];
            if(item==0 || item>=500000 || data.GetExcelSheet<Item>().GetRowOrDefault(item) is not {} row) continue;
            bool match=filter switch{
                0=>!seen.Add(item),1=>cabinet.Contains(item),
                _=>row.ModelMain!=0 && !models.Add((row.ModelMain,row.ModelSub,row.EquipSlotCategory.RowId))};
            if(match && m->PrismBoxStain0Ids[i]==0 && m->PrismBoxStain1Ids[i]==0) plan.Enqueue(new(default,i,item,1,0));
        }
    }
    private void TickInventory(long now)
    {
        if(batch==0) return;
        if(now-lastInventoryPage>600 || !CanManage(batch) || objects.LocalPlayer?.GameObjectId!=owner)
        {ClearBatch();inventoryMessage="狀態已變更，已停止。";return;}
        if(!running || now<due) return;
        if(Visible("SelectYesno") || Visible("Request") || Visible("Trade")) {ClearBatch();inventoryMessage="遇到其他確認視窗，已停止。";return;}
        try
        {
            if(pending is {} last)
            {
                bool ok=batch==36 ? DresserCleared(last) : ReadSlot(last.Bag,last.Index,out var updated,out _) && updated.Item==0;
                if(!ok){ClearBatch();inventoryMessage="未確認操作結果，已停止。";return;}
                pending=null;
            }
            if(!plan.TryDequeue(out var slot)){ClearBatch();inventoryMessage="處理完成。";return;}
            if(!ExecuteSlot(slot)){ClearBatch();inventoryMessage="物品、空位或操作條件不符，已停止。";return;}
            pending=slot;due=now+1800;
        }
        catch{ClearBatch();throw;}
    }
    private static bool DresserCleared(Slot slot)
    {
        var m=MirageManager.Instance();
        return m!=null && m->PrismBoxLoaded && slot.Index<m->PrismBoxItemIds.Length && m->PrismBoxItemIds[slot.Index]==0;
    }
    private bool ExecuteSlot(Slot slot)
    {
        var inv=InventoryManager.Instance();
        if(inv==null) return false;
        if(batch==36)
        {
            var m=MirageManager.Instance();
            if(m==null || !m->PrismBoxLoaded || slot.Index>=m->PrismBoxItemIds.Length || m->PrismBoxItemIds[slot.Index]!=slot.Item) return false;
            if(filter==3 && !selectedSet.Contains(slot.Index)) return false;
            if(filter is 0 or 2)
            {
                bool stillDuplicate=false;
                var sheet=data.GetExcelSheet<Item>();
                var row=sheet.GetRow(slot.Item);
                for(int i=0;i<slot.Index;i++)
                {
                    var other=m->PrismBoxItemIds[i];
                    if(other==0 || other>=500000) continue;
                    if(other==slot.Item || (filter==2 && sheet.GetRowOrDefault(other) is {} candidate &&
                        row.ModelMain!=0 && row.ModelMain==candidate.ModelMain && row.ModelSub==candidate.ModelSub &&
                        row.EquipSlotCategory.RowId==candidate.EquipSlotCategory.RowId))
                    {stillDuplicate=true;break;}
                }
                if(!stillDuplicate) return false;
            }
            return
                m->PrismBoxStain0Ids[slot.Index]==0 && m->PrismBoxStain1Ids[slot.Index]==0 && Empty()!=null && m->RestorePrismBoxItem(slot.Index);
        }
        if(!ReadSlot(slot.Bag,slot.Index,out var current,out bool plain) || current!=slot ||
           Protected() is not {} used || !Eligible(batch,slot,plain,used)) return false;
        if(batch==34) return inv->DiscardItem(slot.Bag,slot.Index)==0;
        return batch==35 && Empty() is {} free && inv->MoveItemSlot(slot.Bag,slot.Index,free.Bag,free.Index,true)==0;
    }
    private void ImportList()
    {
        imported=null;
        try
        {
            if(drDirectory==null) throw new IOException();
            imported=InventoryProfile.DiscardList(drDirectory).ToArray();
            inventoryMessage=$"待匯入 {imported.Length} 項。只合併名單。";
        }
        catch(Exception){inventoryMessage="找不到相容的丟棄清單。";}
    }
    private string ItemName(uint id) => data.GetExcelSheet<Item>().GetRowOrDefault(id)?.Name.ExtractText() ?? id.ToString();
    private void InventoryUi(int id)
    {
        if(id==33)
        {
            ImGui.TextWrapped("取得方式和兌換用途會顯示在物品說明。背包物品按右鍵查看商人與地圖。部分商店沒有座標。");
            if(shopFailed) ImGui.TextWrapped("商店資料或物品說明載入失敗，請檢查日誌。");
            else if(Live(33)) ImGui.TextDisabled(indexed ? "商店資料已就緒" : "正在整理商店資料...");
            return;
        }
        if(batch==id) lastInventoryPage=Environment.TickCount64;
        if(running)
        {
            ImGui.TextUnformatted($"剩餘 {plan.Count} 格");
            if(ImGui.Button("停止")) ClearBatch();
            return;
        }
        if(id==34)
        {
            ImGui.TextWrapped("/ctdiscard 預覽。只處理一般背包中名單內的普通物品。排除裝備、HQ、收藏品與已加工物品。執行會丟棄整格。");
            if(ImGui.Button("預覽舊 DR 丟棄清單")) ImportList();
            if(imported!=null)
            {
                if(ImGui.Button($"合併 {imported.Length} 項至清單")){cfg.Discard=cfg.Discard.Union(imported).ToList();imported=null;changed();ClearBatch();}
                if(imported!=null && ImGui.TreeNode("匯入內容")){foreach(var i in imported) ImGui.TextUnformatted($"{i} {ItemName(i)}");ImGui.TreePop();}
            }
            ImGui.InputInt("物品 ID",ref addId);
            if(ImGui.Button("加入清單") && addId is >0 and <500000 && !cfg.Discard.Contains((uint)addId))
            {cfg.Discard.Add((uint)addId);changed();ClearBatch();}
            if(ImGui.TreeNode($"目前清單 {cfg.Discard.Count} 項"))
            {
                foreach(uint i in cfg.Discard)
                {
                    if(ImGui.SmallButton($"移除##{i}")){cfg.Discard.Remove(i);changed();ClearBatch();break;}
                    ImGui.SameLine();ImGui.TextUnformatted($"{i} {ItemName(i)}");
                }
                ImGui.TreePop();
            }
        }
        if(id==35) ImGui.TextWrapped("/ctgear 預覽。從兵裝庫取出未登錄在任何套裝的裝備，放到背包空位。");
        if(id==36)
        {
            if(ImGui.Checkbox("開啟套裝轉換時自動填入可用部件 (最後確認由你執行)",ref cfg.FillSets)) changed();
            if(ImGui.Combo("取出條件 (保留染色品)",ref filter,new[]{"重複物品","可放入收藏櫃","重複外觀","可轉換套裝"},4)) ClearBatch();
            if(filter==3 && ImGui.Checkbox("也取出不完整套裝",ref cfg.IncludePartialSets)){ClearBatch();changed();}
        }
        if(ImGui.Button("預覽符合物品")) Prepare(id);
        ImGui.TextWrapped(inventoryMessage);
        if(batch!=id || plan.Count==0) return;
        if(ImGui.Button(id==34?"按住 Ctrl 丟棄下列所有物品":"按住 Ctrl 取出下列物品") && ImGui.GetIO().KeyCtrl)
        { running=true; due=Environment.TickCount64; }
        foreach(var s in plan) ImGui.TextUnformatted($"{s.Item}  {ItemName(s.Item)} x{s.Count}");
    }
}
