using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using GameAction=Lumina.Excel.Sheets.Action;

namespace WayneComboTimer;

internal sealed unsafe partial class NexusTools
{
    internal System.Action<int>? OpenToolsPage;
    private Hook<ActionManager.Delegates.UseAction>? faceHook;
    private bool faceFailed;
    private delegate void* FinishAction(FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara* actor,
        uint type,uint id,uint spell,FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectId target,
        Vector3* location,float rotation,short sequence,int variation,int ballista);
    private Hook<FinishAction>? rageHook;
    private bool rageFailed;
    private void UpdateRage(bool active)
    {
        if(!active)
        {
            rageHook?.Dispose();rageHook=null;
            return;
        }
        if(rageHook!=null || rageFailed) return;
        try
        {
            var address=new RoutineNativeSupport(scanner).Function("E8 ?? ?? ?? ?? 41 0F B6 56 ?? 44 0F 28 8C 24 ?? ?? ?? ??");
            rageHook=interop.HookFromAddress<FinishAction>(address,OnComplete);
            rageHook.Enable();
        }
        catch(Exception e)
        {
            rageFailed=true;
            rageHook?.Dispose();rageHook=null;
            log.Warning(e,"Island finish unavailable");
        }
    }
    private void* OnComplete(FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara* actor,
        uint type,uint id,uint spell,FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectId target,
        Vector3* location,float rotation,short sequence,int variation,int ballista)
    {
        var original=rageHook?.Original;
        if(original==null) return null;
        if(id==41593 && !disposed && IndependentRules.IsRage(client.TerritoryType,Live(39) && cfg.ReplaceRage,
            (nint)actor,objects.LocalPlayer?.Address ?? 0,type,id)) id=spell=3549;
        return original(actor,type,id,spell,target,location,rotation,sequence,variation,ballista);
    }
    private uint dragAction;
    private void UpdateFace(bool active)
    {
        if(!active)
        {
            faceHook?.Dispose(); faceHook=null;
            return;
        }
        if(faceHook!=null || faceFailed) return;
        try
        {
            var addr=(nint)ActionManager.MemberFunctionPointers.UseAction;
            if(addr==0) throw new InvalidOperationException("UseAction unavailable");
            faceHook=interop.HookFromAddress<ActionManager.Delegates.UseAction>(addr,FaceBeforeAction);
            faceHook.Enable();
        }
        catch(Exception e)
        {
            faceFailed=true;
            faceHook?.Dispose();faceHook=null;
            log.Warning(e,"Island auto-face unavailable");
        }
    }
    private bool FaceBeforeAction(ActionManager* manager, ActionType type,uint id,ulong target,uint extra,
        ActionManager.UseActionMode mode,uint route,bool* area)
    {
        var hook=faceHook ?? throw new InvalidOperationException("Island action hook not initialized");
        try
        {
            if(type==ActionType.Action && id==41592 && manager!=null && Available && Live(39) && cfg.FaceRage &&
                IndependentRules.Island(client.TerritoryType))
            {
                if(targets.Target==null) commands.ProcessCommand("/tenemy");
                if(targets.Target is { IsTargetable:true, IsDead:false } actor)
                {
                    var pos=actor.Position;
                    manager->AutoFaceTargetPosition(&pos,actor.GameObjectId);
                }
            }
        }
        catch(Exception e){log.Warning(e,"Skipped island auto-face");}
        return hook.Original(manager,type,id,target,extra,mode,route,area);
    }
    private void InfoButtons()
    {
        var addon=gui.GetAddonByName<AtkUnitBase>("MKDInfo");
        if(addon==null || !addon->IsVisible || !addon->IsReady || addon->RootNode==null) return;
        float scale=addon->GetScale();
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().Pos+new Vector2(addon->X+addon->RootNode->Width*scale,addon->Y));
        bool visible=ImGui.Begin("##NexusOCButtons",ImGuiWindowFlags.NoDecoration|ImGuiWindowFlags.NoSavedSettings|
            ImGuiWindowFlags.AlwaysAutoResize|ImGuiWindowFlags.NoFocusOnAppearing|ImGuiWindowFlags.NoMove);
        try
        {
            if(!visible) return;
            if(ImGui.Button("地圖"))
            {
                var map=AgentMap.Instance();
                if(map!=null)
                {
                    if(map->IsAgentActive()) map->Hide();
                    else map->OpenMap(client.MapId,client.TerritoryType,string.Empty,(FFXIVClientStructs.FFXIV.Client.UI.Agent.MapType)1);
                }
            }
            if(ImGui.Button("設定")) OpenToolsPage?.Invoke(39);
        }
        finally {ImGui.End();}
    }
    private void JobActions(byte job)
    {
        if(!cfg.DragActions || !Live(40) || !IndependentRules.Island(client.TerritoryType)) return;
        var row=data.GetExcelSheet<MKDSupportJob>().GetRow(job);
        foreach(var entry in row.Actions)
        {
            uint id=entry.Action.RowId;
            if(id==0 || data.GetExcelSheet<GameAction>().GetRowOrDefault(id) is not {} action) continue;
            ImGui.SameLine();
            ImGui.SmallButton(action.Name.ExtractText()+"##"+id);
            if(ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) dragAction=id;
        }
    }
    private void DropAction()
    {
        if(dragAction==0) return;
        if(!Live(40) || !cfg.DragActions || Combat || !Visible("MKDSupportJobList"))
        {dragAction=0;return;}
        bool release=ImGui.IsMouseReleased(ImGuiMouseButton.Left);
        if(!release && !ImGui.IsMouseDown(ImGuiMouseButton.Left)){dragAction=0;return;}
        uint id=dragAction;
        if(release) dragAction=0;
        var mouse=ImGui.GetMousePos();
        var origin=ImGui.GetMainViewport().Pos;
        var bars=RaptureHotbarModule.Instance();
        if(bars==null) return;
        for(int i=0;i<10;i++)
        {
            var bar=gui.GetAddonByName<AddonActionBarBase>(i==0?"_ActionBar":$"_ActionBar{i:00}");
            if(bar==null || !bar->IsReady || !bar->IsVisible || bar->RaptureHotbarId>=10) continue;
            for(int j=0;j<bar->SlotCount && j<12 && j<bar->ActionBarSlotVector.Count;j++)
            {
                var node=bar->ActionBarSlotVector[j].Icon;
                if(node==null || !node->AtkResNode.IsVisible()) continue;
                var left=origin+new Vector2(node->AtkResNode.ScreenX,node->AtkResNode.ScreenY);
                var right=left+new Vector2(node->AtkResNode.Width,node->AtkResNode.Height)*bar->GetScale();
                if(mouse.X<left.X || mouse.X>=right.X || mouse.Y<left.Y || mouse.Y>=right.Y) continue;
                var slot=bars->GetSlotById(bar->RaptureHotbarId,(uint)j);
                if(slot==null) return;
                bool ok=slot->CommandId==0 || ImGui.GetIO().KeyCtrl;
                ImGui.GetForegroundDrawList().AddRect(left,right,ok?0xff66ff66:0xff4040ff);
                if(release && ok) bars->SetAndSaveSlot(bar->RaptureHotbarId,(uint)j,RaptureHotbarModule.HotbarSlotType.Action,id,false,false);
                return;
            }
        }
    }
}
