using System.Numerics;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private long nextLeave, nextAccept, deadline, nextDialog;
    private ulong npc;
    private uint destination;
    private string choice = "", lastMenu = "";
    private bool selectedArea,waitingPrompt;
    private ulong initialTarget;
    private bool Combat => conditions[ConditionFlag.InCombat];
    private bool Bound => conditions[ConditionFlag.BoundByDuty] || conditions[ConditionFlag.BoundByDuty56] || conditions[ConditionFlag.BoundByDuty95];
    private bool Leave()
    {
        var now=Environment.TickCount64;
        if(!Available || support.Busy || Combat || !Bound || now<nextLeave || (nint)GameMain.MemberFunctionPointers.ExecuteCommand==0) return false;
        nextLeave=now+3500;
        bool accepted=GameMain.ExecuteCommand(819);
        log.Information("Field exit requested zone={Zone} accepted={Accepted}",client.TerritoryType,accepted);
        return accepted;
    }
    private void Commence(long now)
    {
        if(now<nextAccept || Combat || Bound || objects.LocalPlayer is not {} me) return;
        var finder=ContentsFinder.Instance();
        if(finder==null || finder->QueueInfo.QueueState!=ContentsFinderQueueState.Ready ||
           finder->QueueInfo.QueuedClassJobId!=me.ClassJob.RowId) return;
        var addon=gui.GetAddonByName<AddonContentsFinderConfirm>("ContentsFinderConfirm");
        if(addon==null || !addon->IsReady || !addon->IsVisible) return;
        var button=addon->CommenceButton;
        if(button==null || !button->IsEnabled || button->OwnerNode==null) return;
        var click=button->OwnerNode->AtkResNode.AtkEventManager.Event;
        if(click==null) return;
        nextAccept=now+4000;
        log.Information("Commence clicked for zone {Zone}",awaitingZone);
        addon->ReceiveEvent(click->State.EventType,(int)click->Param,click);
    }
    private bool Visible(string name)
    {
        var a=gui.GetAddonByName<AtkUnitBase>(name);
        return a!=null && a->IsReady && a->IsVisible;
    }
    private string islandJourney="",islandYes="",islandNo="";
    private bool planetSent;
    private long npcWaitStart,dialogStart;
    private int interactions;
    private void AbortGate(string reason)
    {
        log.Information("Entry stopped destination={Destination} reason={Reason}",arrivalZone,reason);
        CancelEntry();
        status=reason;
    }
    private uint awaitingZone,arrivalZone;
    private long arrivalTimeout;
    private string Dialogue(string file,uint row) =>
        data.GetExcelSheet<Lumina.Excel.RawRow>(client.ClientLanguage,"custom/009/"+file)
            .GetRow(row).ReadStringColumn(1).ExtractText();
    private void AwaitArrival(long now)
    {
        log.Information("Entry submitted zone={Zone}",arrivalZone);
        awaitingZone=arrivalZone;
        arrivalTimeout=now+60000;
        destination=0;
        status="已送出選擇，等待抵達 "+choice;
    }
    private void CheckArrival(long now)
    {
        if(awaitingZone==0) return;
        if(client.IsLoggedIn && Available && client.TerritoryType==awaitingZone)
            status="已抵達 "+choice;
        else if(!client.IsLoggedIn || now>=arrivalTimeout || !Live(38))
            status="未確認抵達 "+choice;
        else return;
        log.Information("Entry result requested={Zone} actual={Actual} status={Result}",awaitingZone,client.TerritoryType,status);
        awaitingZone=0;
    }
    private bool Enter(string key)
    {
        var route=IndependentRules.Route(key);
        bool cosmic=route.Zone==959;
        if(cosmic && client.TerritoryType==route.Content) return false;
        if(cosmic && IndependentRules.Planet(client.TerritoryType)>=0)
        {
            route=route with {Zone=client.TerritoryType,Point=client.TerritoryType switch {
                1237=>new(-42,11.87f,-95.739f),1291=>new(277.339f,52,-377.432f),
                1310=>new(-204.416f,.5f,66.497f),_=>new(366.121f,204.139f,395.633f)}};
        }
        if(route.Zone==0 || awaitingZone!=0 || Visible("WKSPlanetSelect") || !Available || support.Busy || objects.LocalPlayer is not {} me || !IndependentRules.CanEnter(cfg.TravelToGate ? route.Zone : client.TerritoryType,
           Bound || destination!=0 || conditions[ConditionFlag.InDutyQueue],Visible("Talk") || Visible("SelectString") || Visible("SelectYesno"),Combat,route.Zone)) return false;
        choice=route.Zone switch {
            135=>data.GetExcelSheet<TerritoryType>().GetRow(1055).PlaceName.Value.Name.ExtractText(),
            959 or 1237 or 1291 or 1310 or 1319=>data.GetExcelSheet<TerritoryType>().GetRow(route.Content).PlaceName.Value.Name.ExtractText(),
            _=>data.GetExcelSheet<ContentFinderCondition>().GetRow(route.Content).Name.ExtractText()};
        if(choice.Length==0) return false;
        if(route.Zone==1278)
        {
            var sheet=data.GetExcelSheet<Lumina.Excel.RawRow>(client.ClientLanguage,"custom/009/CtsMkdEntrance_00929");
            islandJourney=OccultGate.Format(sheet.GetRow(1).ReadStringColumn(1),choice);
            islandYes=sheet.GetRow(9).ReadStringColumn(1).ExtractText();
            islandNo=sheet.GetRow(10).ReadStringColumn(1).ExtractText();
            if(islandJourney.Length==0 || islandYes.Length==0 || islandNo.Length==0) return false;
        }
        arrivalZone=cosmic?route.Content:route.Zone==135?1055u:
            data.GetExcelSheet<ContentFinderCondition>().GetRow(route.Content).TerritoryType.RowId;
        if(arrivalZone==0) return false;
        point=route.Point;
        territory=client.TerritoryType;
        destination=route.Content;
        npc=0;planetSent=false;interactions=0;npcWaitStart=0;
        log.Information("Field entry requested source={Source} zone={Zone}",territory,arrivalZone);
        if(territory!=route.Zone)
        {
            try {if(BeginTravel(route.Zone)) return true;}
            catch(Exception e){log.Warning(e,"Could not begin gate travel");}
            CancelEntry();return false;
        }
        if(Vector3.Distance(point,me.Position)>4)
        {
            try
            {
                if(!nav.Ready()){CancelEntry();return false;}
                deadline=Environment.TickCount64+90000;
                nextDialog=0;
                status="前往入口 NPC";
                return true;
            }
            catch {CancelEntry();return false;}
        }
        if(territory==1278)
        {
            nextDialog=0;
            deadline=Environment.TickCount64+30000;
            return true;
        }
        if(!InteractGate()){CancelEntry();return false;}
        return true;
    }
    private Vector3 point;
    private readonly FateNavigation nav=new(pi);
    private bool InteractGate()
    {
        nav.Stop();
        if(objects.LocalPlayer is not {} me || Visible("Talk") || Visible("SelectString") || Visible("SelectYesno")) return false;
        var candidates=objects.Where(x=>x.ObjectKind==ObjectKind.EventNpc && x.IsTargetable && IndependentRules.GateNpc(territory,x.BaseId) &&
            Vector3.Distance(x.Position,point)<2 && Vector3.Distance(x.Position,me.Position)<5).Take(2).ToArray();
        initialTarget=targets.Target?.GameObjectId ?? 0;
        if(candidates.Length!=1 || !FateGame.Interact(candidates[0])) return false;
        npc=candidates[0].GameObjectId;
        interactions++;
        log.Information("Entry NPC {Npc} interaction {Attempt}",candidates[0].BaseId,interactions);
        dialogStart=Environment.TickCount64;
        selectedArea=waitingPrompt=false;
        lastMenu="";
        nextDialog=Environment.TickCount64+(territory==1278 ? 40 : 400);
        if(interactions==1) deadline=nextDialog+18000;
        status="等待入口對話 "+choice;
        return true;
    }
    private void CancelEntry()
    {
        if(destination==0 && awaitingZone==0) return;
        awaitingZone=0;
        gateZone=transit=0;
        nav.Stop();
        status="已結束入口對話流程";
        destination=0;
    }
    private bool OwnedIslandDialog()
    {
        if(disposed || !IndependentRules.IslandMenu(client.TerritoryType,destination,npc!=0,waitingPrompt) ||
            territory!=1278 || !Live(38) || !Available || Combat || Bound || Environment.TickCount64>=deadline) return false;
        return objects.SearchById(npc) is {} source && IndependentRules.GateNpc(1278,source.BaseId)
            && objects.LocalPlayer is {} player && Vector3.Distance(source.Position,player.Position)<=6
            && (targets.Target is not {} t || t.GameObjectId==npc || t.GameObjectId==initialTarget);
    }
    private static string[]? MenuEntries(AddonSelectString* addon)
    {
        if(addon==null || !addon->IsReady || !addon->IsVisible) return null;
        int count=addon->PopupMenu.PopupMenu.EntryCount;
        if(count is <1 or >20) return null;
        var items=new string[count];
        for(int i=0;i<count;i++)
        {
            var ptr=(nint)addon->PopupMenu.PopupMenu.EntryNames[i].Value;
            if(ptr==0) return null;
            items[i]=MemoryHelper.ReadSeStringNullTerminated(ptr).TextValue;
        }
        return items;
    }
    internal void BeforeEntryDraw(AddonEvent type,AddonArgs args)
    {
        if(destination is not (1018 or 1093) || !OwnedIslandDialog()) return;
        if(args.AddonName=="SelectString")
        {
            var entries=MenuEntries((AddonSelectString*)args.Addon.Address);
            if(entries==null || IndependentRules.IslandOption(entries,islandJourney,islandYes,islandNo,selectedArea)<0) return;
        }
        else if(args.AddonName!="Talk" || selectedArea || !conditions[ConditionFlag.OccupiedInEvent]) return;
        // Suppress this draw only. Never alter addon visibility or click during rendering.
        args.PreventOriginal();
    }
    private void TickEntry(long now)
    {
        if(destination==0 || now<nextDialog) return;
        if(now>=deadline){AbortGate("進場逾時，已停止。");return;}
        if(Combat || Bound || conditions[ConditionFlag.InDutyQueue]) {AbortGate("角色已進入戰鬥、任務或排隊。");return;}
        if(npc==0)
        {
            if(cfg.Interrupt && (keys[Dalamud.Game.ClientState.Keys.VirtualKey.W] || keys[Dalamud.Game.ClientState.Keys.VirtualKey.S] ||
               keys[Dalamud.Game.ClientState.Keys.VirtualKey.A] || keys[Dalamud.Game.ClientState.Keys.VirtualKey.D]))
            {CancelEntry();status="已手動中斷進場尋路。";return;}
            if(objects.LocalPlayer is not {} me || Visible("SelectString") || Visible("Talk") || Visible("SelectYesno"))
            {CancelEntry();return;}
            if(Vector3.Distance(me.Position,point)>4)
            {
                try {nav.Travel(me.Position,point,false,now);}
                catch {CancelEntry();status="尋路服務無法使用。";}
            }
            else if(!InteractGate())
            {
                if(npcWaitStart==0) npcWaitStart=now;
                if(territory!=1278 || now-npcWaitStart>=8000) AbortGate("入口 NPC 未載入或無法唯一辨識。");
                else nextDialog=now+500;
            }
            return;
        }
        if(objects.SearchById(npc) is not {} source || !IndependentRules.GateNpc(territory,source.BaseId) ||
            objects.LocalPlayer is not {} player || Vector3.Distance(player.Position,source.Position)>6 ||
            (targets.Target is {} other && other.GameObjectId!=npc && other.GameObjectId!=initialTarget))
        { CancelEntry();return; }
        nextDialog=now+(territory==1278 ? 60 : 450);
        if(waitingPrompt)
        {
            var prompt=gui.GetAddonByName<AddonSelectYesno>("SelectYesno");
            if(prompt==null || !prompt->IsReady || !prompt->IsVisible || prompt->PromptText==null) return;
            if(Visible("SelectString") || Visible("WKSPlanetSelect")) return;
            string question=prompt->PromptText->NodeText.ToString();
            bool correct=planetSent
                ? IndependentRules.Exact(question,data.GetExcelSheet<Addon>().GetRow(17015).Text.ExtractText())
                : territory==135 ? IndependentRules.Exact(question,Dialogue("CtsMjiEntrance_00798",4))
                : territory==886 ? IndependentRules.Exact(question,Dialogue("CtsHwdSkyIsland_00636",38))
                : IndependentRules.ConfirmGate(question,choice);
            if(!correct)
            {destination=0;status="無法確認目的地，請手動確認。";return;}
            var yes=prompt->YesButton;
            if(yes==null || !yes->IsEnabled || yes->OwnerNode==null) return;
            var click=yes->OwnerNode->AtkResNode.AtkEventManager.Event;
            if(click==null) return;
            AwaitArrival(now);
            prompt->ReceiveEvent(click->State.EventType,(int)click->Param,click);
            return;
        }
        bool cosmic=IndependentRules.Planet(destination)>=0;
        if(cosmic && selectedArea)
        {
            var picker=gui.GetAddonByName<AtkUnitBase>("WKSPlanetSelect");
            if(picker==null || !picker->IsReady || !picker->IsVisible) return;
            AtkValue* args=stackalloc AtkValue[3];
            if(!PlanetSelection.Prepare(args,IndependentRules.Planet(destination))) {CancelEntry();return;}
            waitingPrompt=planetSent=true;
            picker->FireCallback(3,args,true);
            return;
        }
        var addon=gui.GetAddonByName<AddonSelectString>("SelectString");
        if(addon==null || !addon->IsReady || !addon->IsVisible)
        {
            var talk=gui.GetAddonByName<AddonTalk>("Talk");
            if(talk!=null && talk->IsReady && talk->IsVisible)
            {
                dialogStart=now;
                talk->FireCallbackInt(0);
            }
            else if(territory==1278 && IndependentRules.RetryNpc(now-dialogStart,interactions,selectedArea,
                conditions[ConditionFlag.OccupiedInEvent] || Visible("SelectYesno") || Visible("ContentsFinderConfirm")))
            {
                if(!InteractGate()) AbortGate("無法重新與入口 NPC 對話。");
            }
            return;
        }
        if(MenuEntries(addon) is not {} options) return;
        var menu=string.Join("|",options);
        if(menu==lastMenu) return;
        int index=cosmic ? IndependentRules.ExactOption(options,Dialogue("CtsWksEntrance_00921",territory==959?6u:18u))
            : territory==1278 ? IndependentRules.IslandOption(options,islandJourney,islandYes,islandNo,selectedArea)
            : territory==135 ? IndependentRules.ExactOption(options,Dialogue("CtsMjiEntrance_00798",7))
            : territory==886 ? IndependentRules.ExactOption(options,Dialogue("CtsHwdSkyIsland_00636",34))
            : IndependentRules.Match(options,choice);
        if(cosmic && index<0 && territory==959 && destination==1237 &&
           (index=IndependentRules.ExactOption(options,Dialogue("CtsWksEntrance_00921",2)))>=0)
            AwaitArrival(now);
        if(index<0) {AbortGate("入口選單不符，未選擇。");return;}
        log.Information("Entry menu zone={Zone} confirmation={Confirm} index={Index}",arrivalZone,selectedArea,index);
        lastMenu=menu;
        if(territory is 628 or 886 or 135) waitingPrompt=true;
        else if(!cosmic && selectedArea) AwaitArrival(now);
        selectedArea=true;
        AtkValue value=default;
        value.SetInt(index);
        addon->FireCallback(1,&value,true);
    }
}
