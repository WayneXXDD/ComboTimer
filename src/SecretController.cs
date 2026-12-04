using System.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Action = System.Action;

namespace WayneComboTimer;

internal sealed class SecretController : IDisposable
{
    private readonly IDalamudPluginInterface pi;
    private readonly IDataManager data;
    private readonly IClientState client;
    private readonly IObjectTable objects;
    private readonly ICondition conditions;
    private readonly IGameInteropProvider interop;
    private readonly ISigScanner scanner;
    private readonly IPluginLog log;
    private readonly SecretSettings settings;
    private readonly Action changed;
    private readonly Func<string,bool?> query;
    private readonly DrModuleState[] source = Enumerable.Repeat(DrModuleState.Unknown,5).ToArray();
    private readonly ISecretNative?[] natives = new ISecretNative?[5];
    private readonly string?[] faults = new string?[5];
    private readonly Exception?[] pending = new Exception?[5];
    private RoutineNativeSupport? memory;
    private volatile bool sourceRequested = true;
    private long sourceTime, playersAt;
    private bool playersAround, disposed;
    internal SecretController(IDalamudPluginInterface pi, IDataManager data, IClientState client, IObjectTable objects,
        ICondition conditions, IGameInteropProvider interop, ISigScanner scanner, IPluginLog log,
        SecretSettings settings, Action changed)
    {
        this.pi=pi; this.data=data; this.client=client; this.objects=objects; this.conditions=conditions;
        this.interop=interop; this.scanner=scanner; this.log=log; this.settings=settings; this.changed=changed;
        var gate = pi.GetIpcSubscriber<string,bool?>("DailyRoutines.IsModuleEnabled");
        query = name => gate.InvokeFunc(name);
        pi.ActivePluginsChanged += PluginsChanged;
        client.TerritoryChanged += TerritoryChanged;
    }
    internal bool Enabled(int feature) => settings.Enabled(feature);
    internal string? BlockReason(int feature) => source[feature] switch
    {
        DrModuleState.Active => "DR / FDR 的同名模組已啟用，Nexus 對應功能已自動關閉。",
        DrModuleState.Unknown => "無法確認 DR / FDR 的同名模組狀態，暫停此功能。",
        DrModuleState.Ambiguous => "同時載入多個 DR / FDR，無法確認同名模組狀態。",
        _ => null,
    };
    internal string Status(int feature) => faults[feature] ?? BlockReason(feature) ??
        (!Enabled(feature) ? "此功能已關閉。" : feature == 1 && conditions[ConditionFlag.Fishing] &&
            settings.Fishing.PauseWhenPlayersAround && playersAround ? "附近有其他玩家，暫停取消釣魚動畫。" :
            natives[feature]?.Active == true ? "已啟用。" : "等待角色可操作或功能觸發。");
    internal void SetEnabled(int feature, bool value)
    {
        if (disposed || value && BlockReason(feature) is not null) return;
        settings.SetEnabled(feature,value); faults[feature]=null; pending[feature]=null;
        TryRelease(feature); sourceRequested=true; changed();
    }
    private void PluginsChanged(IActivePluginsChangedEventArgs _)
    { sourceRequested=true; PauseAll(); }
    private void TerritoryChanged(uint _)
    { playersAt=0; PauseAll(); }
    private void PauseAll()
    {
        foreach (var native in natives) if (native is not null) native.Active=false;
    }
    private bool Ready => client.IsLoggedIn && objects.LocalPlayer is not null &&
        !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51];
    private void CheckSources()
    {
        if (!sourceRequested && sourceTime!=0 && Stopwatch.GetElapsedTime(sourceTime).TotalMilliseconds<500) return;
        sourceTime=Stopwatch.GetTimestamp();
        int loaded=pi.InstalledPlugins.Count(p=>p.IsLoaded && DrModuleRules.IsSource(p.InternalName));
        for (int i=0;i<5;i++)
        {
            bool? active=null; bool success=false;
            if (loaded==1) try { active=query(SecretRules.SourceModules[i]); success=true; } catch { }
            source[i]=DrModuleRules.Resolve(loaded,active,success);
            if (source[i]==DrModuleState.Active && settings.Enabled(i))
            { settings.SetEnabled(i,false); changed(); }
        }
        sourceRequested=false;
    }
    private void UpdatePlayers(long now)
    {
        if (playersAt!=0 && now-playersAt<1000) return;
        playersAt=now; playersAround=false;
        if (!Ready || !(settings.InstantReturn || settings.Fishing.Enabled && settings.Fishing.PauseWhenPlayersAround)) return;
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
        !conditions[(ConditionFlag)55] && !conditions[(ConditionFlag)59] && !playersAround;
    internal void Update()
    {
        if (disposed) return;
        CheckSources();
        long now=Environment.TickCount64;
        UpdatePlayers(now);
        for (int i=0;i<5;i++)
        {
            int feature=i;
            var error=Interlocked.Exchange(ref pending[i],null);
            if (error is not null) Fail(i,error);
            if (!settings.Enabled(i) || source[i]!=DrModuleState.Clear || faults[i] is not null)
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
        pi.ActivePluginsChanged-=PluginsChanged; client.TerritoryChanged-=TerritoryChanged;
        for (int i=0;i<5;i++) TryRelease(i);
    }
}
