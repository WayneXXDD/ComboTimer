using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace WayneComboTimer;

internal sealed class FateBossMod(IDalamudPluginInterface pi)
{
    private readonly ICallGateSubscriber<string, string?> getPreset = pi.GetIpcSubscriber<string, string?>("BossMod.Presets.Get");
    private readonly ICallGateSubscriber<string?> getActive = pi.GetIpcSubscriber<string?>("BossMod.Presets.GetActive");
    private readonly ICallGateSubscriber<string, bool> setActive = pi.GetIpcSubscriber<string, bool>("BossMod.Presets.SetActive");
    private readonly ICallGateSubscriber<bool> clearActive = pi.GetIpcSubscriber<bool>("BossMod.Presets.ClearActive");
    private readonly ICallGateSubscriber<bool> isForceDisabled = pi.GetIpcSubscriber<bool>("BossMod.Presets.GetForceDisabled");
    private readonly ICallGateSubscriber<bool> forceDisable = pi.GetIpcSubscriber<bool>("BossMod.Presets.SetForceDisabled");
    private string? owned;
    private string? previous;
    private bool wasForceDisabled;

    internal bool Exists(string name)
    {
        try { return name.Length != 0 && getPreset.InvokeFunc(name) is not null; }
        catch (IpcError) { return false; }
    }

    internal bool Begin(string name)
    {
        if (owned != null) return string.Equals(getActive.InvokeFunc(), owned, StringComparison.Ordinal);
        previous = getActive.InvokeFunc();
        wasForceDisabled = isForceDisabled.InvokeFunc();
        if (string.Equals(previous, name, StringComparison.Ordinal)) return true;
        if (!setActive.InvokeFunc(name)) return false;
        owned = name;
        return true;
    }

    internal void End()
    {
        if (owned is not { } name) return;
        owned = null;
        try
        {
            if (!string.Equals(getActive.InvokeFunc(), name, StringComparison.Ordinal)) return;
            if (wasForceDisabled) forceDisable.InvokeFunc();
            else if (previous is null || !setActive.InvokeFunc(previous)) clearActive.InvokeFunc();
        }
        catch (IpcError) { /* BMR has already unloaded. */ }
        finally { previous = null; wasForceDisabled = false; }
    }
}
