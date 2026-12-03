using Dalamud.Game.Agent;
using Dalamud.Game.Agent.AgentArgTypes;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Common.Lua;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class CutsceneSkipNative(IAgentLifecycle agents) : IDisposable
{
    private delegate byte HandleInput(UIInputModule* self, float delta);
    private delegate nint Play(EventFramework* self, lua_State* state);
    // lua_CFunction is int(lua_State*), including the four source registration functions.
    private delegate int LuaFunction(lua_State* state);
    private readonly RoutineHookLifetime lifetime = new();
    private Hook<HandleInput> input = null!;
    private Hook<Play> play = null!;
    private Hook<UIState.Delegates.IsCutsceneSeen> seen = null!;
    private Hook<LuaFunction> scene = null!, staff = null!, continued = null!, login = null!;
    private bool registered;
    private CutsceneBranchPatch? patch;
    internal volatile bool Active, InputAllowed;
    internal void Initialize(RoutineNativeSupport memory, IGameInteropProvider interop)
    {
        patch = new CutsceneBranchPatch(memory);
        lifetime.Add(patch);
        input = RoutineNativeSupport.Hook<HandleInput>(lifetime,interop,memory.Function(RoutineSignatures.SceneCutsceneHandleInput),Input);
        play = RoutineNativeSupport.Hook<Play>(lifetime,interop,memory.Function(RoutineSignatures.ScenePlayCutscene),PlayScene);
        seen = RoutineNativeSupport.Hook<UIState.Delegates.IsCutsceneSeen>(lifetime,interop,(nint)UIState.MemberFunctionPointers.IsCutsceneSeen,Seen);
        var first = memory.Function(RoutineSignatures.SceneLuaBaseSig01);
        var second = memory.Function(RoutineSignatures.SceneLuaBaseSig02);
        scene = RoutineNativeSupport.Hook<LuaFunction>(lifetime,interop,memory.Lua(first,"PlayCutScene"),Scene);
        staff = RoutineNativeSupport.Hook<LuaFunction>(lifetime,interop,memory.Lua(second,"PlayStaffRoll"),Staff);
        continued = RoutineNativeSupport.Hook<LuaFunction>(lifetime,interop,memory.Lua(second,"PlayToBeContinued"),Continued);
        login = RoutineNativeSupport.Hook<LuaFunction>(lifetime,interop,memory.Lua(second,"IsEnterTerritoryEventLogin"),Login);
        agents.RegisterListener(AgentEvent.PostReceiveEvent,Dalamud.Game.Agent.AgentId.PointMenu,OnPointMenu);
        registered = true;
        lifetime.Enable();
    }
    private byte Input(UIInputModule* self, float delta)
    {
        if (Active && InputAllowed && self != null && self->CutsceneSkipCallback != null)
        {
            var callback = self->CutsceneSkipCallback;
            var option = new AtkValue { Type = AtkValueType.Int, Int = 0 };
            var result = default(AtkValue);
            callback->ReceiveEvent(&result,&option,1,11);
        }
        return input.Original(self,delta);
    }
    private nint PlayScene(EventFramework* self, lua_State* state) => Active ? 1 : play.Original(self,state);
    private bool Seen(UIState* self, uint id) => Active || seen.Original(self,id);
    private int Scene(lua_State* state)
    {
        if (!Active || state == null || state->top == null || state->top >= state->stack_last) return scene.Original(state);
        var value = state->top;
        value->tt = 2; value->value.n = 1; state->top++;
        return 1;
    }
    private int Staff(lua_State* state) => Active ? 1 : staff.Original(state);
    private int Continued(lua_State* state) => Active ? 1 : continued.Original(state);
    private int Login(lua_State* state) => Active ? 1 : login.Original(state);
    private void OnPointMenu(AgentEvent _, AgentArgs args)
    {
        if (!Active || args is not AgentReceiveEventArgs received || received.ValueCount == 0 || received.AtkValues == 0 ||
            received.Agent.Address == 0) return;
        var values = (AtkValue*)received.AtkValues;
        if (values[0].Int != 12) return;
        var agent = (AgentPointMenu*)received.Agent.Address;
        var context = agent->Context;
        if (context == null) return;
        long count = context->Entries.Count;
        if (count is <= 0 or > 32) { agent->Hide(); return; }
        int mask = 0;
        if (agent->CompletionData != null) agent->CompletionData->TryGetValue(context->PointMenuId,out mask,false);
        int index = RoutineRules.FirstIncomplete((int)count,mask);
        if (index < 0) { agent->Hide(); return; }
        agent->SelectedIndex = index;
        agent->SendEntryToAddon((uint)index);
        // Resolve through the lifecycle owner again after the call, which can replace its context.
        if (received.Agent.Address == (nint)agent) agent->Hide();
    }
    internal void HandoffPatch() => patch?.Forget();
    public void Dispose()
    {
        Active = InputAllowed = false;
        try { if (registered) { agents.UnregisterListener(OnPointMenu); registered = false; } }
        finally { lifetime.Dispose(); }
    }
}
