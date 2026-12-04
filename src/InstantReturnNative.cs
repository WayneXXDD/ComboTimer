using System.Numerics;
using Dalamud;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace WayneComboTimer;

internal sealed unsafe class InstantReturnNative : SecretNativeBase
{
    private delegate void Return(AgentInterface* agent);
    private Hook<Return> hook = null!;
    private readonly Func<bool> allowed;
    private readonly Func<uint> territory;
    private long cooldownAt;
    private uint pendingPlayer, pendingTerritory;
    internal InstantReturnNative(RoutineNativeSupport memory, IGameInteropProvider interop,
        Func<bool> allowed, Func<uint> territory, Action<Exception> failure) : base(failure)
    {
        this.allowed = allowed; this.territory = territory;
        Initialize(() =>
        {
            if (!memory.IsCode((nint)ActionManager.MemberFunctionPointers.GetActionStatus) ||
                !memory.IsCode((nint)ActionManager.MemberFunctionPointers.StartCooldown) ||
                !memory.IsCode((nint)ActionManager.MemberFunctionPointers.UseActionLocation) ||
                !memory.IsCode((nint)GameMain.MemberFunctionPointers.ExecuteCommand))
                throw new InvalidOperationException("Return action bindings are unavailable in this game version.");
            Lifetime.Add(new ReturnBranchPatch(memory));
            hook = RoutineNativeSupport.Hook<Return>(Lifetime,interop,memory.Function(SecretSignatures.Return),Detour);
        });
    }
    public override bool Active
    {
        get => base.Active;
        set { base.Active = value; if (!value) cooldownAt = 0; }
    }
    private void Detour(AgentInterface* agent)
    {
        if (!Active) { hook.Original(agent); return; }
        try
        {
            if (!allowed()) { hook.Original(agent); return; }
            var player = Control.GetLocalPlayer();
            var manager = ActionManager.Instance();
            if (player == null || manager == null || manager->GetActionStatus((ActionType)1,6) == 582)
            { hook.Original(agent); return; }
            bool success;
            if (player->DrawData.CustomizeData.Race != 3) success = GameMain.ExecuteCommand(214);
            else
            {
                Vector3 location = default;
                success = manager->UseActionLocation((ActionType)5,8,0xe0000000,&location);
            }
            if (!success) { hook.Original(agent); return; }
            manager->StartCooldown((ActionType)1,6);
            pendingPlayer = player->EntityId; pendingTerritory = territory();
            cooldownAt = Environment.TickCount64 + 1000;
        }
        catch (Exception error) { Fault(error); }
    }
    public override void Tick(long now)
    {
        if (cooldownAt == 0 || now < cooldownAt) return;
        cooldownAt = 0;
        var player = Control.GetLocalPlayer();
        var manager = ActionManager.Instance();
        if (Active && manager != null && player != null && player->EntityId == pendingPlayer && territory() == pendingTerritory)
            manager->StartCooldown((ActionType)1,6);
    }
}
internal sealed class ReturnBranchPatch : IRoutineHook
{
    private readonly nint address;
    private readonly byte[] original;
    private bool owned;
    internal ReturnBranchPatch(RoutineNativeSupport memory)
    {
        address = memory.Function(SecretSignatures.ReturnBranch); original = memory.Read(address,2);
        if (original[0] != 0x75) throw new InvalidOperationException("The Return branch has changed or is already patched.");
    }
    public void Enable()
    {
        if (owned) return;
        if (!SafeMemory.ReadBytes(address,2,out var bytes) || !bytes.SequenceEqual(original))
            throw new InvalidOperationException("The Return branch no longer matches the reviewed original.");
        if (!SafeMemory.WriteBytes(address,[0x90,0x90])) throw new InvalidOperationException("Could not enable the Return branch.");
        owned = true;
    }
    public void Disable()
    {
        if (!owned) return;
        if (!SafeMemory.ReadBytes(address,2,out var bytes)) throw new InvalidOperationException("Could not inspect the owned Return branch.");
        if (bytes.SequenceEqual(new byte[] {0x90,0x90}) && !SafeMemory.WriteBytes(address,original))
            throw new InvalidOperationException("Could not restore the Return branch.");
        owned = false;
    }
    public void Dispose() => Disable();
}
