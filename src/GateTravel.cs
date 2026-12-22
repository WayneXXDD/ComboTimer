using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private uint gateZone,transit;
    private long travelEnd;
    private bool shardRequested;
    private bool Travel(uint zone,uint required=0)
    {
        if(!Available || Combat || Bound || support.Busy || running || zone==0 || client.TerritoryType==zone) return false;
        var telepo=Telepo.Instance();
        if(telepo==null || telepo->ActiveTeleportRequest) return false;
        var list=telepo->UpdateAetheryteList();
        if(list==null) return false;
        uint selected=0, gil=uint.MaxValue;
        foreach(var item in *list)
        {
            if((required!=0 && item.AetheryteId!=required) || item.TerritoryId!=zone || item.AetheryteId==0 || item.SubIndex!=0 || item.Ward!=0 || item.GilCost>=gil) continue;
            selected=item.AetheryteId;
            gil=item.GilCost;
        }
        return selected!=0 && telepo->Teleport(selected,0);
    }
    private bool BeginTravel(uint zone)
    {
        if(!cfg.TravelToGate || !nav.Ready()) return false;
        gateZone=zone;
        transit=IndependentRules.Hub(zone);
        if(transit!=territory && !Travel(transit,zone==959?175u:0u)) return false;
        travelEnd=Environment.TickCount64+55000;
        deadline=travelEnd+60000;
        nextDialog=0;
        shardRequested=false;
        status="前往入口所在區域";
        return true;
    }
    private void CheckTravel(long now)
    {
        if(!Live(38) || !client.IsLoggedIn || now>=travelEnd || Combat || Bound ||
            !IndependentRules.ExpectedZone(territory,transit,gateZone,client.TerritoryType))
        {CancelEntry();status="已停止跨區進場。";return;}
        if(!Available || client.TerritoryType==0) return;
        if(cfg.Interrupt && (keys[Dalamud.Game.ClientState.Keys.VirtualKey.W] || keys[Dalamud.Game.ClientState.Keys.VirtualKey.S] ||
           keys[Dalamud.Game.ClientState.Keys.VirtualKey.A] || keys[Dalamud.Game.ClientState.Keys.VirtualKey.D]))
        {AbortGate("已手動中斷跨區進場。");return;}
        if(client.TerritoryType==gateZone)
        {
            territory=gateZone;
            gateZone=transit=0;
            nextDialog=now+1500;
            status="已抵達入口區域";
            return;
        }
        if(client.TerritoryType!=transit || shardRequested) return;
        if(territory!=transit)
        {
            territory=transit;nextDialog=now+2000;return;
        }
        if(now<nextDialog) return;
        nextDialog=now+1200;
        try
        {
            shardRequested=gateZone==886
                ? pi.GetIpcSubscriber<bool>("Lifestream.AethernetTeleportToFirmament").InvokeFunc()
                : pi.GetIpcSubscriber<uint,bool>("Lifestream.AethernetTeleportById").InvokeFunc(
                    gateZone==1278?239u:163u);
            if(!shardRequested){CancelEntry();status="請靠近都市傳送網再試。";}
        }
        catch(Exception){CancelEntry();status="都市傳送網需要可用的 Lifestream。";}
    }
}
