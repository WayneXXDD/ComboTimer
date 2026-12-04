using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Action = System.Action;

namespace WayneComboTimer;

internal sealed class SecretController : IDisposable
{
    private readonly IDataManager data;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly IGameInteropProvider interop;
    private readonly ISigScanner scanner;
    private readonly IPluginLog log;
    private readonly SecretSettings settings;
    private readonly Action changed;
    private readonly ISecretNative?[] natives = new ISecretNative?[SecretRules.Count];
    private readonly string?[] faults = new string?[SecretRules.Count];
    private readonly Exception?[] pending = new Exception?[SecretRules.Count];
    private RoutineNativeSupport? memory;
    private long playersAt;
    private bool playersAround, disposed;
    internal SecretController(IDataManager data, IClientState client, IObjectTable objects,
        ICondition conditions, IGameInteropProvider interop, ISigScanner scanner, IPluginLog log,
        SecretSettings settings, Action changed)
    {
        this.data=data; this.client=client; this.objects=objects; this.conditions=conditions;
        this.interop=interop; this.scanner=scanner; this.log=log; this.settings=settings; this.changed=changed;
        client.TerritoryChanged += TerritoryChanged;
    }
    internal bool Enabled(int feature) => settings.Enabled(feature);
    internal string Status(int feature) => faults[feature] ??
        (!Enabled(feature) ? "此功能已關閉。" : feature == 1 && conditions[ConditionFlag.Fishing] &&
            settings.Fishing.PauseWhenPlayersAround && playersAround ? "附近有其他玩家，暫停取消釣魚動畫。" :
            feature == 3 && settings.ReturnPauseWhenPlayersAround && playersAround ? "附近有其他玩家，使用原本的返回流程。" :
            feature == 5 && settings.Teleport.PauseWhenPlayersAround && playersAround ? "附近有其他玩家，使用原本的傳送流程。" :
            natives[feature]?.Active == true ? "已啟用。" : "等待角色可操作或功能觸發。");
    internal void SetEnabled(int feature, bool value)
    {
        if (disposed) return;
        settings.SetEnabled(feature,value); faults[feature]=null; pending[feature]=null;
        TryRelease(feature); RefreshPlayers(); changed();
    }
    internal void RefreshPlayers() => playersAt=0;
    private void TerritoryChanged(uint _)
    { playersAt=0; PauseAll(); }
    private void PauseAll()
    {
        foreach (var native in natives) if (native is not null) native.Active=false;
    }
    private bool Ready => client.IsLoggedIn && objects.LocalPlayer is not null &&
        !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51];
    private void UpdatePlayers(long now)
    {
        if (playersAt!=0 && now-playersAt<1000) return;
        playersAt=now; playersAround=false;
        if (!Ready || !(settings.InstantReturn && settings.ReturnPauseWhenPlayersAround || settings.Fishing.Enabled && settings.Fishing.PauseWhenPlayersAround || settings.Teleport.Enabled)) return;
        var local=objects.LocalPlayer;
        foreach (var obj in objects)
            if (obj is IPlayerCharacter player && player.EntityId!=local!.EntityId &&
                player.ClassJob.RowId!=0 && player.HomeWorld.RowId!=65535 && player.CurrentWorld.RowId!=65535)
            { playersAround=true; break; }
    }
    private uint SprintAction()
    {
        var player=objects.LocalPlayer;
        uint normal=data.GetExcelSheet<GeneralAction>()?.GetRowOrDefault(4)?.Action.RowId ?? 3u;
        var territory=data.GetExcelSheet<TerritoryType>()?.GetRowOrDefault(client.TerritoryType);
        var job=player is null ? null : data.GetExcelSheet<ClassJob>()?.GetRowOrDefault(player.ClassJob.RowId);
        return player is null || player.ClassJob.RowId==0 ? normal :
            SecretRules.SprintAction((int)(territory?.TerritoryIntendedUse.RowId ?? 0),job?.DohDolJobIndex ?? -1,normal);
    }
    private bool ReturnAllowed() => Ready && !client.IsPvP &&
        !conditions[(ConditionFlag)55] && !conditions[(ConditionFlag)59] &&
        SecretRules.NearbyAllowed(settings.ReturnPauseWhenPlayersAround,playersAround);
    private bool TeleportAllowed() => Ready && SecretRules.NearbyAllowed(settings.Teleport.PauseWhenPlayersAround,playersAround);
    private TeleportPlayer? TeleportPlayerSnapshot()
    {
        var player=objects.LocalPlayer;
        return !Ready || player is null ? null : new(player.GameObjectId,player.EntityId,client.TerritoryType,player.Position,player.Rotation);
    }
    internal void Update()
    {
        if (disposed) return;
        long now=Environment.TickCount64;
        UpdatePlayers(now);
        for (int i=0;i<SecretRules.Count;i++)
        {
            int feature=i;
            var error=Interlocked.Exchange(ref pending[i],null);
            if (error is not null) Fail(i,error);
            if (!settings.Enabled(i) || faults[i] is not null)
            { TryRelease(i); continue; }
            try
            {
                if (!Ready) { if (natives[i] is not null) natives[i]!.Active=false; continue; }
                memory ??= new(scanner);
                natives[i] ??= i switch
                {
                    0 => new WalkableCastingNative(memory,interop,e=>QueueFailure(feature,e)),
                    1 => new FishingAnimationNative(memory,interop,e=>QueueFailure(feature,e)),
                    2 => new InstantSprintNative(memory,interop,SprintAction,e=>QueueFailure(feature,e)),
                    3 => new InstantReturnNative(memory,interop,ReturnAllowed,()=>client.TerritoryType,e=>QueueFailure(feature,e)),
                    4 => new NoClipNative(memory,interop,e=>QueueFailure(feature,e)),
                    5 => new InstantTeleportNative(memory,interop,TeleportAllowed,TeleportPlayerSnapshot,()=>playersAround,e=>QueueFailure(feature,e)),
                    _ => throw new ArgumentOutOfRangeException(nameof(feature)),
                };
                natives[i]!.Active=i!=1 || SecretRules.Fishing(true,conditions[ConditionFlag.Fishing],
                    settings.Fishing.PauseWhenPlayersAround,playersAround);
                natives[i]!.Tick(now);
            }
            catch (Exception failure) { Fail(i,failure); }
        }
    }
    private void QueueFailure(int feature, Exception error) => Interlocked.Exchange(ref pending[feature],error);
    private void Fail(int feature, Exception error)
    {
        faults[feature]="此功能已暫停：初始化或執行失敗。請查看紀錄；其他模組不受影響。";
        log.Error(error,"Secret module {Module} stopped.",SecretRules.Names[feature]);
        TryRelease(feature);
    }
    private void TryRelease(int feature)
    {
        var native=natives[feature];
        if (native is null) return;
        native.Active=false;
        try { native.Dispose(); natives[feature]=null; }
        catch (Exception error)
        {
            faults[feature]="復原此功能時發生錯誤，請查看紀錄。";
            log.Error(error,"Could not restore Secret module {Module}.",SecretRules.Names[feature]);
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed=true; PauseAll();
        client.TerritoryChanged-=TerritoryChanged;
        for (int i=0;i<SecretRules.Count;i++) TryRelease(i);
    }
}
