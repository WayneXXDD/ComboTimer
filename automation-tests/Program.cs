using WayneComboTimer;

int checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new InvalidOperationException(message);
}

Check(DrModuleRules.IsSource("DailyRoutines") && DrModuleRules.IsSource("FuckDailyRoutines") &&
    !DrModuleRules.IsSource("Other"), "Only the supplied DR/FDR source identities should participate in conflict checks.");
Check(DrModuleRules.Resolve(0, null, false) == DrModuleState.Clear, "No source must not block the module.");
Check(DrModuleRules.Resolve(1, false, true) == DrModuleState.Clear, "A disabled source module must not block Nexus.");
Check(DrModuleRules.Resolve(1, true, true) == DrModuleState.Active, "An enabled source module must block Nexus.");
Check(DrModuleRules.Resolve(1, null, true) == DrModuleState.Unknown, "Unknown provider results must not mean disabled.");
Check(DrModuleRules.Resolve(1, false, false) == DrModuleState.Unknown, "Failed IPC must fail closed.");
Check(DrModuleRules.Resolve(2, false, true) == DrModuleState.Ambiguous, "Two shared IPC providers must not be trusted.");

if (args.Length == 1)
{
    DrLookup.Configure(true, args[0]);
    foreach (string key in new[] {"LargerIME","LargerColorantColoringPreviewComponent","CustomizeSightDistance","CustomizeGameObjectScale","NoUIFade","PFPageSizeCustomize","AutoRepair","AutoTalkSkip","AutoCutsceneSkip","AutoSpeedMultiplier","AutoFate","AutoRequestItemSubmit","AutoShowItemNPCShopInfo","AutoDiscard","AutoMoveGearsNotInSet","AutoGlamourDresser"})
        Console.WriteLine($"{key} = {DrLookup.Query(key, _ => null)}");
}
var file = Path.GetTempFileName();
try
{
    File.WriteAllText(file, """{"ModuleEnabled":{"m_c9161e09":false,"m_ee61c133":true,"PFPageSizeCustomize":false,"CustomizeGameObject":true,"m_2bff4b69":false}}""");
    DrLookup.Configure(true,file);
    Check(DrLookup.Query("LargerIME", _ => null)==false,"disabled via file");
    Check(DrLookup.Query("LargerIME", k=>k!="m_c9161e09")==false,"Real ID beats stale name");
    Check(DrLookup.Query("LargerIME", k=>k=="LargerIME"?true:null)==true,"Legacy IPC when ID missing");
    Check(DrLookup.Query("AutoDiscard", _=>throw new IOException())==null,"Unknown must stay blocked");
    Check(DrLookup.Query("CustomizeSightDistance", _ => throw new IOException())==true,"enabled via file");
    Check(DrLookup.Query("PFPageSizeCustomize", _ => null)==false,"original key");
    Check(DrLookup.Query("CustomizeGameObjectScale", _ => null)==false,"ignore stale scale");
    Check(DrLookup.Query("AutoTalkSkip", _ => null)==null,"missing");
    int requests=0;
    bool? Probe(string key){requests++;return false;}
    for(int i=0;i<100;i++)Check(DrLookup.Cached("AutoDiscard",Probe)==false,"Same source");
    Check(requests==1,"Coalesce repeated UI checks");
    DrLookup.Configure(true,file);
    Check(DrLookup.Cached("AutoDiscard",_=>true)==true,"Provider change invalidates cached answers");
    Check(DrLookup.Query("LargerIME", key => key=="m_c9161e09"?true:null)==true,"ID IPC first");
    Check(DrLookup.Query("LargerIME", _ => true)==true,"active IPC wins");
    Check(DrLookup.Query("CustomizeSightDistance", _ => false)==false,"disabled IPC wins");
    File.WriteAllText(file,"{");
    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(3));
    Check(DrLookup.FromFile("m_c9161e09",Environment.TickCount64+2000)==null,"bad file");
    File.WriteAllText(file,"""{"ModuleEnabled":{"m_c9161e09":true}}""");
    Check(DrLookup.FromFile("m_c9161e09",Environment.TickCount64+4000)==true,"recovery");
    DrLookup.Configure(false,file);
    Check(DrLookup.Query("LargerIME", _ => null)==null,"FDR isolation");
}
finally { File.Delete(file); DrLookup.Configure(false,null); }

Console.WriteLine($"PASS: {checks} DR / FDR conflict resolution checks.");
