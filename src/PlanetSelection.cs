using FFXIVClientStructs.FFXIV.Component.GUI;
namespace WayneComboTimer;
internal static unsafe class PlanetSelection
{
    internal static bool Prepare(AtkValue* args,int index)
    {
        if(args==null || index is <0 or >3) return false;
        args[0]=args[1]=args[2]=default;
        args[0].SetInt(11);
        args[1].SetUInt((uint)index);
        args[2].SetUInt(1);
        return true;
    }
}
