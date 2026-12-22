using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private bool Travel(uint zone)
    {
        if(!Available || Combat || Bound || support.Busy || running || zone==0 || client.TerritoryType==zone) return false;
        var telepo=Telepo.Instance();
        if(telepo==null || telepo->ActiveTeleportRequest) return false;
        var list=telepo->UpdateAetheryteList();
        if(list==null) return false;
        uint selected=0, gil=uint.MaxValue;
        foreach(var item in *list)
        {
            if(item.TerritoryId!=zone || item.AetheryteId==0 || item.SubIndex!=0 || item.Ward!=0 || item.GilCost>=gil) continue;
            selected=item.AetheryteId;
            gil=item.GilCost;
        }
        return selected!=0 && telepo->Teleport(selected,0);
    }
}
