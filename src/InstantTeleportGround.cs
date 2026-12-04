using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace WayneComboTimer;

internal static unsafe class InstantTeleportGround
{
    internal static Vector3 BelowGround(Vector3 position)
    {
        var framework=Framework.Instance();
        if (framework == null || framework->BGCollisionModule == null ||
            framework->BGCollisionModule->SceneManager == null) return position - Vector3.UnitY * 100;
        var manager=framework->BGCollisionModule->SceneManager;
        if (manager->NumScenes == 0) return position - Vector3.UnitY * 100;
        var origin=new Vector4(position + Vector3.UnitY * .5f,1);
        var direction=-Vector3.UnitY;
        float distance=1000, best=float.PositiveInfinity;
        var args=new RaycastParams { Algorithm=0, Origin=&origin, Direction=&direction, MaxDistance=&distance };
        Vector3 ground=position;
        foreach (var scene in manager->Scenes)
        {
            if (scene == null) continue;
            RaycastHit hit=default;
            if (scene->Raycast(&hit,1,&args) && hit.Distance < best && float.IsFinite(hit.Distance))
            { best=hit.Distance; ground=hit.Point; }
        }
        return ground - Vector3.UnitY * 100;
    }
}
