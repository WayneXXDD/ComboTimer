using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private const string ConvertWindow="MiragePrismPrismSetConvert";
    private readonly HashSet<ushort> selectedSet=[];
    private int fillIndex=-1;
    private uint fillNormal,fillHigh;
    private long waitMenu;
    private nint convertOwner;
    private readonly HashSet<int> triedParts=[];
    private void PrepareSets(MirageManager* manager)
    {
        selectedSet.Clear();
        var items=new Dictionary<uint,ushort>();
        for(ushort i=0;i<manager->PrismBoxItemIds.Length;i++)
        {
            var item=manager->PrismBoxItemIds[i];
            if(item>0 && item<500000 && manager->PrismBoxStain0Ids[i]==0 && manager->PrismBoxStain1Ids[i]==0)
                items.TryAdd(item,i);
        }
        foreach(var set in data.GetExcelSheet<MirageStoreSetItem>())
        {
            if(set.RowId==0 || items.ContainsKey(set.RowId)) continue;
            uint[] parts=[set.Body.RowId,set.Bracelets.RowId,set.Earrings.RowId,set.Feet.RowId,set.Hands.RowId,
                set.Head.RowId,set.Legs.RowId,set.Necklace.RowId,set.Ring.RowId,set.MainHand.RowId,set.OffHand.RowId];
            foreach(var index in IndependentRules.SelectParts(parts,items,cfg.IncludePartialSets))
                if(selectedSet.Add(index)) plan.Enqueue(new(default,index,manager->PrismBoxItemIds[index],1,0));
        }
    }
    private void ResetFill()
    {
        fillIndex=-1;waitMenu=0;convertOwner=0;triedParts.Clear();
    }
    private void FillSlots(long now)
    {
        if(!cfg.FillSets || !Live(36) || batch!=0 || Combat || !Visible(ConvertWindow) ||
           Visible("Request") || Visible("SelectYesno") || Visible("Trade"))
        {if(convertOwner!=0) ResetFill();return;}
        var a=gui.GetAddonByName<AtkUnitBase>(ConvertWindow);
        if(a==null || a->AtkValues==null || a->AtkValuesCount<21) return;
        if(convertOwner!=(nint)a){ResetFill(); convertOwner=(nint)a;}
        uint count=a->AtkValues[20].UInt;
        if(count==0 || count>12 || a->AtkValuesCount<=27+(count-1)*7) return;
        var menu=gui.GetAddonByName<AtkUnitBase>("ContextIconMenu");
        bool opened=menu!=null && menu->IsVisible && menu->IsReady;
        if(fillIndex>=0)
        {
            if(now>=waitMenu || fillIndex>=count || a->AtkValues[25+7*fillIndex].UInt!=9999 ||
               a->AtkValues[26+7*fillIndex].UInt!=fillNormal || a->AtkValues[27+7*fillIndex].UInt!=fillHigh)
            {fillIndex=-1;return;}
            if(!opened) return;
            AtkValue* pick=stackalloc AtkValue[5];
            for(int j=0;j<5;j++) pick[j]=default;
            pick[0].SetInt(0);pick[1].SetInt(0);pick[2].SetUInt(1021003);pick[3].SetUInt(0);pick[4].SetInt(0);
            fillIndex=-1;
            waitMenu=now+550;
            menu->FireCallback(5,pick,false);
            return;
        }
        if(opened || now<waitMenu) return;
        for(int i=0;i<count;i++)
        {
            int first=25+i*7;
            if(!IndependentRules.NeedsPart(a->AtkValues[first].UInt,a->AtkValues[first+1].UInt,a->AtkValues[first+2].UInt) ||
               !triedParts.Add(i)) continue;
            AtkValue* args=stackalloc AtkValue[2];
            args[0]=args[1]=default;
            args[0].SetInt(13);args[1].SetInt(i);
            fillNormal=a->AtkValues[first+1].UInt;fillHigh=a->AtkValues[first+2].UInt;
            fillIndex=i;waitMenu=now+1500;
            a->FireCallback(2,args,false);
            return;
        }
    }
}
