using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using Treasure = FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    private readonly List<(Vector3 position,string text,uint color)> marks=[];
    private readonly Dictionary<byte,string> jobs=[];
    private long nextChest,nextDismount;
    private bool hasBocchi;
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<bool> ownership=pi.GetIpcSubscriber<bool>("BOCCHI.OwnsIslandActions");
    private bool OwnedByBocchi()
    {
        if(!hasBocchi) return false;
        try {return ownership.InvokeFunc();}
        catch(Dalamud.Plugin.Ipc.Exceptions.IpcError){return true;}
    }
    private void LoadJobs()
    {
        if(jobs.Count>0) return;
        foreach(var job in data.GetExcelSheet<MKDSupportJob>())
            if(job.RowId<24 && job.Name.ExtractText() is {Length:>0} name) jobs[(byte)job.RowId]=name;
    }
    private bool SwitchJob(string input)
    {
        if(!(Live(40) || Live(41)) || !Available || Combat || !IndependentRules.Island(client.TerritoryType) || input.Length==0) return false;
        LoadJobs();
        if(!byte.TryParse(input,out var id))
        {
            var matches=jobs.Where(j=>j.Value.Equals(input,StringComparison.OrdinalIgnoreCase) ||
                data.GetExcelSheet<MKDSupportJob>().GetRow(j.Key).NameEnglish.ExtractText().Equals(input,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length!=1) return false;
            id=matches[0].Key;
        }
        if(!jobs.ContainsKey(id)) return false;
        var agent=AgentMKDSupportJobList.Instance();
        if(agent==null) return false;
        agent->ChangeSupportJob(id);
        return true;
    }
    private void Jobs(bool inGame)
    {
        LoadJobs();
        for(int i=0;i<cfg.Order.Count;i++)
        {
            byte id=cfg.Order[i];
            if(!jobs.TryGetValue(id,out var name)) continue;
            ImGui.PushID(id);
            if(!inGame)
            {
                int to=ImGui.SmallButton("上移") ? i-1 : i;
                ImGui.SameLine();
                if(ImGui.SmallButton("下移")) to=i+1;
                if(to!=i && to>=0 && to<cfg.Order.Count)
                {
                    (cfg.Order[i],cfg.Order[to])=(cfg.Order[to],cfg.Order[i]);
                    changed();
                    ImGui.PopID();break;
                }
                ImGui.SameLine();
                ImGui.TextUnformatted($"{id}  {name}");
            }
            else if(ImGui.Button($"{id}  {name}") && !SwitchJob(id.ToString()))
                chat.PrintError("[Nexus HUD] 目前無法切換輔助職業。");
            if(inGame) JobActions(id);
            ImGui.PopID();
        }
    }
    private void HelperUi()
    {
        void Check(string label,ref bool b){if(ImGui.Checkbox(label,ref b)) changed();}
        Check("情報面板旁顯示地圖與設定",ref cfg.ShowInfoButtons);
        Check("狂戰士使用技能時面向目標",ref cfg.FaceRage);
        Check("狂戰士技能替換 (僅本人施放完成時)",ref cfg.ReplaceRage);
        if(rageFailed) ImGui.TextWrapped("找不到對應的施放完成函式，技能替換已停止。");
        if(faceFailed) ImGui.TextWrapped("面向功能載入失敗，已停用。");
        Check("手動移動時中斷入口尋路",ref cfg.Interrupt);
        Check("標示胡蘿蔔",ref cfg.MarkCarrots);
        Check("標示調查點",ref cfg.MarkSurvey);
        Check("標示寶箱",ref cfg.MarkChests);
        Check("標示 FATE",ref cfg.MarkFates);
        Check("標示 CE",ref cfg.MarkCe);
        Check("抵達進行中的 CE 或 FATE 時下坐騎",ref cfg.Dismount);
        Check("接近時開箱 (BOCCHI 執行時交給它處理)",ref cfg.OpenChest);
        if(cfg.OpenChest && ImGui.SliderFloat("距離",ref cfg.Range,1,5)) changed();
    }
    private void Scan(long now)
    {
        marks.Clear();
        if(objects.LocalPlayer is not {} me) return;
        bool bocchi=(cfg.OpenChest || cfg.Dismount) && OwnedByBocchi();
        bool arrive=false;
        var pos=me.Position;
        bool autoDismount=cfg.Dismount && !bocchi && now>=nextDismount && conditions[ConditionFlag.Mounted];
        bool open=cfg.OpenChest && !bocchi && now>=nextChest && !Combat && !conditions[ConditionFlag.OccupiedInEvent];
        if(cfg.MarkSurvey || cfg.MarkCarrots || cfg.MarkChests || open)
        foreach(var obj in objects)
        {
            if(!obj.IsTargetable) continue;
            if(obj.ObjectKind==ObjectKind.EventObj)
            {
                if(cfg.MarkSurvey && obj.BaseId==2014695) marks.Add((obj.Position,"調查點",0xffddff44));
                if(cfg.MarkCarrots && obj.BaseId==2010139) marks.Add((obj.Position,"胡蘿蔔",0xff3399ff));
            }
            else if(obj.ObjectKind==ObjectKind.Treasure && obj.Address!=0)
            {
                var chest=(Treasure*)obj.Address;
                if((chest->Flags & (Treasure.TreasureFlags.Opened|Treasure.TreasureFlags.FadedOut))!=0) continue;
                if(cfg.MarkChests) marks.Add((obj.Position,"寶箱",0xff66eeff));
                if(open && now>=nextChest &&
                    Vector3.Distance(pos,obj.Position)<=Math.Clamp(cfg.Range,1,5) && FateGame.Interact(obj)) nextChest=now+3500;
            }
        }
        if(cfg.MarkFates || autoDismount)
        foreach(var fate in fates)
        {
            if(!fates.IsValid(fate) || fate.TerritoryType.RowId!=territory || fate.Radius<=0) continue;
            if(cfg.MarkFates) marks.Add((fate.Position,"FATE "+fate.Name.TextValue,0xffffcf55));
            if(fate.State==Dalamud.Game.ClientState.Fates.FateState.Running && Vector3.Distance(pos,fate.Position)<fate.Radius) arrive=true;
        }
        var container=cfg.MarkCe || (autoDismount && !arrive) ? DynamicEventContainer.GetInstance() : null;
        if(container!=null)
            foreach(ref var ev in container->Events)
            {
                if(ev.State==DynamicEventState.Inactive || ev.MapMarker.Position==Vector3.Zero) continue;
                if(cfg.MarkCe) marks.Add((ev.MapMarker.Position,"CE "+ev.Name.ToString(),0xff99aaff));
                if(ev.State==DynamicEventState.Battle && Vector3.Distance(pos,ev.MapMarker.Position)<15) arrive=true;
            }
        if(autoDismount && arrive &&
            (nint)GameMain.MemberFunctionPointers.ExecuteCommand!=0)
        {nextDismount=now+5000;GameMain.ExecuteCommand(101);}
    }
    internal void Overlay()
    {
        if((!Live(33) && !Live(39) && !Live(40)) || !Available){dragAction=0;return;}
        if(Live(33)) ShopWindow();
        if(!IndependentRules.Island(client.TerritoryType)){dragAction=0;return;}
        if(Live(39) && cfg.ShowInfoButtons) InfoButtons();
        DropAction();
        if(Live(39))
        {
            var draw=ImGui.GetBackgroundDrawList();
            foreach(var mark in marks)
                if(gui.WorldToScreen(mark.position,out var at))
                {
                    draw.AddText(at+Vector2.One,0xff000000,mark.text);
                    draw.AddText(at,mark.color,mark.text);
                }
        }
        if(Live(40) && Visible("MKDSupportJobList"))
        {
            bool show=ImGui.Begin("輔助職業##NexusJobs");
            try {if(show) Jobs(true);}
            finally {ImGui.End();}
        }
    }
}
