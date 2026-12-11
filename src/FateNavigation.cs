using System.Numerics;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace WayneComboTimer;

// Public vnavmesh IPC. Do not change global tolerance, rebuild the mesh, or cancel other clients' queries.
internal sealed class FateNavigation(IDalamudPluginInterface pi) : IDisposable
{
    private readonly ICallGateSubscriber<bool> ready = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
    private readonly ICallGateSubscriber<Vector3, float, float, Vector3?> nearest =
        pi.GetIpcSubscriber<Vector3, float, float, Vector3?>("vnavmesh.Query.Mesh.NearestPoint");
    private readonly ICallGateSubscriber<Vector3, bool, float, Vector3?> floor =
        pi.GetIpcSubscriber<Vector3, bool, float, Vector3?>("vnavmesh.Query.Mesh.PointOnFloor");
    private readonly ICallGateSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> find =
        pi.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>("vnavmesh.Nav.PathfindCancelable");
    private readonly ICallGateSubscriber<List<Vector3>, bool, object?> move =
        pi.GetIpcSubscriber<List<Vector3>, bool, object?>("vnavmesh.Path.MoveTo");
    private readonly ICallGateSubscriber<List<Vector3>> waypoints =
        pi.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
    private readonly ICallGateSubscriber<bool> running = pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
    private readonly ICallGateSubscriber<bool> simpleMove = pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
    private readonly ICallGateSubscriber<object?> stop = pi.GetIpcSubscriber<object?>("vnavmesh.Path.Stop");

    private CancellationTokenSource? query;
    private Task<List<Vector3>>? pending;
    private Vector3 destination;
    private Vector3? ownedEndpoint;
    private bool flying;
    private bool landing;
    private long retryAt;

    internal bool Ready() => ready.InvokeFunc();

    internal void Travel(Vector3 from, Vector3 to, bool fly, long now, bool land = false)
    {
        if (Vector3.DistanceSquared(destination, to) > 16 || flying != fly || landing != land)
        {
            Stop();
            destination = to;
            flying = fly;
            landing = land;
        }

        if (pending is not null)
        {
            if (!pending.IsCompleted) return;
            Task<List<Vector3>> finished = pending;
            pending = null;
            query?.Dispose();
            query = null;
            if (!finished.IsCompletedSuccessfully) { _ = finished.Exception; retryAt = now + 1500; return; }
            List<Vector3> path = finished.Result;
            if (path.Count == 0 || path.Any(p => !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
                || running.InvokeFunc() || simpleMove.InvokeFunc())
            {
                retryAt = now + 1500;
                return;
            }
            move.InvokeAction(path, fly);
            ownedEndpoint = path[^1];
            return;
        }

        if (running.InvokeFunc() || simpleMove.InvokeFunc() || now < retryAt) return;
        ownedEndpoint = null;
        Vector3? ground = land ? floor.InvokeFunc(to + Vector3.UnitY * 6, false, 8) : null;
        if (land && ground is null) { retryAt = now + 1500; return; }
        Vector3 goal = ground is { } landingPoint ? landingPoint + Vector3.UnitY :
            fly ? to + Vector3.UnitY * 4 : nearest.InvokeFunc(to, 6, 16) ?? to;
        query = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        pending = find.InvokeFunc(from, goal, fly, query.Token);
        retryAt = now + 750;
    }

    internal void Stop()
    {
        if (query is not null)
        {
            query.Cancel();
            query.Dispose();
            query = null;
        }
        if (pending is { } task)
        {
            _ = task.ContinueWith(failed => _ = failed.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            pending = null;
        }
        if (ownedEndpoint is not { } endpoint) return;
        ownedEndpoint = null;
        try
        {
            var path = waypoints.InvokeFunc();
            if (path.Count != 0 && Vector3.DistanceSquared(path[^1], endpoint) < 0.01f)
                stop.InvokeAction();
        }
        catch (IpcError) { /* The provider was unloaded. */ }
    }

    public void Dispose() => Stop();
}
