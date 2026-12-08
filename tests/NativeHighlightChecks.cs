using System.Text.Json;
using WayneComboTimer;

internal static class NativeHighlightChecks
{
    internal static void Run(string? path)
    {
        if (path is null) throw new Exception("Contextual next-combo checks require pinned Global metadata.");
        int checks = 0;
        void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
        var rows = JsonSerializer.Deserialize<ComboActionData[]>(File.ReadAllText(path))!;
        var catalog = new ComboHintCatalog(rows);
        uint[] output = new uint[8];
        Func<uint, uint> identity = static id => id;
        Func<uint, bool> allLit = static _ => true, noneLit = static _ => false;
        void Expect(uint job, uint native, uint[] wanted, ComboHighlightState state = ComboHighlightState.None,
            uint last = 0, bool active = true, bool recent = true, bool area = false, byte level = 100,
            byte gun = 0, byte mana = 0, byte lemure = 0, byte dance = 0, byte kaeshi = 0,
            byte danceIndex = 0, Func<uint, uint>? adjust = null, Func<uint, bool>? lit = null)
        {
            var c = new ComboChainContext(native, active, last, recent, area, state, gun, mana, lemure, dance, kaeshi, danceIndex);
            int count = catalog.FillNext(c, job, level, output, adjust ?? identity, lit ?? allLit);
            bool matches = job == 41
                ? output.AsSpan(0, count).SequenceEqual(wanted)
                : output.Take(count).Order().SequenceEqual(wanted.Order());
            Check(matches,
                $"Next chain: job={job}, native={native}, last={last}, level={level}, state={state}; expected [{string.Join(',', wanted)}], got [{string.Join(',', output.Take(count))}]");
            foreach (uint id in output.Take(count))
                Check(catalog.TryGet(id, out var data) && data.Available(job, level), "Every result is learned by the current job");
        }

        // Complete normal-combo traces: every preceding GCD has its actual immediate next step.
        // All unrelated actions deliberately report highlighted. They must never enter these results.
        var traces = new (uint Job, uint Last, uint[] Next)[]
        {
            (19,9,[15]), (19,15,[3539]), (19,3539,[]), (19,7381,[16457]), (19,16457,[]),
            (21,31,[37]), (21,37,[42,45]), (21,42,[]), (21,45,[]), (21,41,[16462]), (21,16462,[]),
            (32,3617,[3623]), (32,3623,[3632]), (32,3632,[]), (32,3621,[16468]), (32,16468,[]),
            (37,16137,[16139]), (37,16139,[16145]), (37,16145,[]), (37,16141,[16149]), (37,16149,[]),
            (22,16479,[36954,36955]), (22,36954,[25771]), (22,25771,[3554]), (22,3554,[36952]),
            (22,36955,[25772]), (22,25772,[3556]), (22,3556,[36952]), (22,36952,[]),
            (22,25770,[7397]), (22,7397,[16477]), (22,16477,[]),
            (30,2240,[2242]), (30,2242,[2255,3563]), (30,2255,[]), (30,3563,[]), (30,2254,[16488]), (30,16488,[]),
            (34,36963,[7478,7479,7480]), (34,7478,[7481]), (34,7479,[7482]),
            (34,7480,[]), (34,7481,[]), (34,7482,[]), (34,25780,[7484,7485]), (34,7484,[]), (34,7485,[]),
            (39,24373,[24374]), (39,24374,[24375]), (39,24375,[]), (39,24376,[24377]), (39,24377,[]),
            (31,7411,[7412]), (31,7412,[7413]), (31,7413,[]),
            (38,15989,[15990]), (38,15990,[]), (38,15993,[15994]), (38,15994,[]),
            (35,7504,[7512]), (35,7512,[7516]), (35,7516,[]),
            (35,7525,[16530]), (35,7526,[16530]), (35,16530,[25858]), (35,25858,[]),
            (43,44879,[44883]), (43,44883,[44885]), (43,44885,[]),
            (1,9,[15]), (3,31,[37]), (4,75,[78,87]), (29,2240,[2242])
        };
        foreach (var t in traces)
        {
            Expect(t.Job, t.Last, t.Next, last:t.Last);
            Expect(t.Job, t.Last, t.Next, last:t.Last, lit:noneLit);
            Expect(t.Job, t.Last, [], last:t.Last, active:false);
        }
        // Ready burst abilities must not replace an unrelated basic combo continuation.
        Expect(19,9,[15],ComboHighlightState.AtonementReady,last:9);
        Expect(21,37,[42,45],ComboHighlightState.PrimalRuinationReady,last:37);
        Expect(32,3623,[3632],ComboHighlightState.Delirium,last:3623);
        Expect(37,16139,[16145],last:16139);
        Expect(31,7411,[7412],ComboHighlightState.ExcavatorReady,last:7411);
        Expect(35,7527,[7528],last:7527,mana:3,adjust:id=>id==7512?7528u:id);
        Expect(19,0,[],ComboHighlightState.AtonementReady,active:false,last:9);
        Expect(21,0,[],ComboHighlightState.PrimalRuinationReady,active:false,last:31);
        Expect(37,0,[],active:false);
        Expect(31,0,[],ComboHighlightState.ExcavatorReady,active:false,last:7413);
        Expect(35,0,[],active:false,mana:3,last:7516);

        // Screenshot regression: an actual Dancer green proc takes priority, never a guessed future RNG result.
        Expect(38,15989,[15990],last:15989);
        Expect(38,15989,[15991],ComboHighlightState.DancerSymmetry,last:15989);
        Expect(38,15989,[15992],ComboHighlightState.DancerFlow,last:15989);
        Expect(38,15989,[15991,15992],ComboHighlightState.DancerSymmetry|ComboHighlightState.DancerFlow,last:15989);
        Expect(38,15989,[15990],last:15991); // Proc was consumed; the native Fountain continuation still exists.
        Expect(38,15990,[15992],ComboHighlightState.DancerFlow,last:15990,active:false);
        Expect(38,15993,[15995],ComboHighlightState.DancerSymmetry,last:15993,area:true);
        Expect(38,15993,[15995,15996],ComboHighlightState.DancerSymmetry|ComboHighlightState.DancerFlow,area:true);
        Expect(38,15989,[15990],ComboHighlightState.DancerSymmetry,level:19);
        for (byte step=1;step<=4;step++)
            Expect(38,15989,[(uint)(15998+step)],ComboHighlightState.Dancing|ComboHighlightState.DancerSymmetry,dance:step);
        Expect(38,15989,[],ComboHighlightState.Dancing,dance:0,danceIndex:0);
        Expect(38,15989,[16003],ComboHighlightState.Dancing,dance:0,danceIndex:2);
        Expect(38,15989,[16004],ComboHighlightState.Dancing|ComboHighlightState.TechnicalDance,dance:0,danceIndex:4);

        // Viper stages: starter Honed state, then venom selects the next branch, not both starter icons.
        Expect(41,0,[34606],ComboHighlightState.HonedSteel,active:false);
        Expect(41,0,[34607],ComboHighlightState.HonedReavers,active:false);
        Expect(41,0,[34614],ComboHighlightState.HonedSteel,active:false,area:true);
        Expect(41,0,[34615],ComboHighlightState.HonedReavers,active:false,area:true);
        Expect(41,0,[],active:false);
        foreach(uint start in new uint[]{34606,34607})
        {
            Expect(41,start,[34608],ComboHighlightState.HonedReavers|ComboHighlightState.Flankstung);
            Expect(41,start,[34608],ComboHighlightState.Flanksbane);
            Expect(41,start,[34609],ComboHighlightState.Hindstung);
            Expect(41,start,[34609],ComboHighlightState.Hindsbane);
            Expect(41,start,[34609,34608]);
            Expect(41,start,[34609],lit:id=>id==34609);
            Expect(41,start,[34608],level:19);
        }
        Expect(41,34608,[34610],ComboHighlightState.Flankstung);
        Expect(41,34608,[34611,34610],ComboHighlightState.Hindsbane);
        Expect(41,34609,[34612],ComboHighlightState.Hindstung);
        Expect(41,34609,[34613,34612],ComboHighlightState.Flanksbane);
        Expect(41,34610,[34607],ComboHighlightState.HonedReavers);
        Expect(41,34613,[34606],ComboHighlightState.HonedSteel);
        foreach(uint start in new uint[]{34614,34615})
        {
            Expect(41,start,[34616],ComboHighlightState.Grimhunters,area:true);
            Expect(41,start,[34617],ComboHighlightState.Grimskins,area:true);
            Expect(41,start,[34617,34616],area:true);
        }
        Expect(41,34616,[34618],ComboHighlightState.Grimhunters,area:true);
        Expect(41,34617,[34619],ComboHighlightState.Grimskins,area:true);
        Expect(41,34617,[34619,34618],area:true);
        Expect(41,34619,[34614],ComboHighlightState.HonedSteel,area:true);
        Expect(41,34606,[],ComboHighlightState.Reawakened|ComboHighlightState.HonedSteel);

        // Started subchains are shown independently of the ordinary combo timer, and expire safely.
        Expect(19,0,[16460],ComboHighlightState.AtonementReady,last:3539,active:false);
        Expect(19,0,[36918],ComboHighlightState.SupplicationReady,last:16460,active:false);
        Expect(19,0,[36919],ComboHighlightState.SepulchreReady,last:36918,active:false);
        Expect(19,0,[],ComboHighlightState.SepulchreReady,last:36918,active:false,recent:false);
        Expect(19,0,[],last:16460,active:false);
        Expect(19,16459,[25748]); Expect(19,25748,[25749]); Expect(19,25749,[25750]);
        Expect(21,0,[36925],ComboHighlightState.PrimalRuinationReady,last:25753,active:false);
        Expect(21,0,[],last:25753,active:false);
        Expect(32,0,[36929],ComboHighlightState.Delirium,last:36928,active:false);
        Expect(32,0,[36930],ComboHighlightState.Delirium,last:36929,active:false);
        Expect(32,0,[],last:36929,active:false);
        Expect(37,0,[16147],active:false,gun:1); Expect(37,0,[16150],active:false,gun:2);
        Expect(37,0,[36938],active:false,gun:3); Expect(37,0,[36939],active:false,gun:4);
        Expect(37,0,[],active:false,gun:3,level:99);
        Expect(34,36963,[7480,7481,7482],ComboHighlightState.Meikyo);
        Expect(34,25780,[7484,7485],ComboHighlightState.Meikyo,area:true);
        Expect(34,0,[25782],active:false,last:25781,kaeshi:4);
        Expect(34,0,[],active:false,last:25781,kaeshi:0); // A cancelled cast must not invent its follow-up.
        Expect(34,0,[16486],ComboHighlightState.TsubameReady,last:7487,active:false);
        Expect(34,0,[16485],ComboHighlightState.KaeshiGokenReady,last:7488,active:false);
        Expect(34,0,[36967],ComboHighlightState.TendoGokenReady,last:36965,active:false);
        Expect(34,0,[36968],ComboHighlightState.TendoSetsugekkaReady,last:36966,active:false);
        Expect(34,0,[],ComboHighlightState.TsubameReady,last:36963,active:false);
        Expect(39,24373,[24382],ComboHighlightState.SoulReaver|ComboHighlightState.EnhancedGibbet);
        Expect(39,24373,[24383],ComboHighlightState.SoulReaver|ComboHighlightState.EnhancedGallows);
        Expect(39,24373,[36970,36971],ComboHighlightState.Executioner);
        Expect(39,24376,[36972],ComboHighlightState.Executioner,area:true);
        Expect(39,0,[24395],ComboHighlightState.Enshrouded|ComboHighlightState.EnhancedVoid,lemure:4,active:false);
        Expect(39,0,[24396],ComboHighlightState.Enshrouded|ComboHighlightState.EnhancedCross,lemure:3,active:false);
        Expect(39,0,[24397],ComboHighlightState.Enshrouded,lemure:3,active:false,area:true);
        Expect(39,0,[24398],ComboHighlightState.Enshrouded,lemure:1,active:false);
        Expect(39,0,[],ComboHighlightState.Enshrouded,lemure:0,active:false);
        Expect(31,7411,[36978],ComboHighlightState.Overheated);
        Expect(31,7411,[7410],ComboHighlightState.Overheated,level:67);
        Expect(31,7411,[36978],ComboHighlightState.Overheated,level:68);
        Expect(31,7411,[16497],ComboHighlightState.Overheated,area:true);
        Expect(31,0,[36981],ComboHighlightState.ExcavatorReady,last:25788,active:false);
        Expect(35,0,[7525,7526],last:7529,mana:3,active:false);
        Expect(35,0,[7525],last:7529,mana:3,active:false,level:69);
        Expect(35,0,[],last:7529,mana:0,active:false);
        Expect(35,0,[37002],last:7530,active:false,adjust:id=>id==7513?37002u:id);
        Expect(35,0,[37003],last:37002,active:false,adjust:id=>id==7513?37003u:id);
        Expect(35,0,[],last:7530,active:false,adjust:_=>25858); // Unrelated rotation hook is rejected.

        // Source/job/level and replacement guardrails.
        Expect(22,75,[78],level:17); Expect(22,75,[78,87],level:18);
        Expect(19,15,[21],level:59); Expect(19,15,[3539],level:60);
        Expect(31,7411,[2868],level:59); Expect(31,7411,[7412],level:60);
        Expect(34,36963,[7478],level:17);
        Expect(20,0,[]); Expect(35,9,[]);
        Expect(22,75,[36954,36955],adjust:_=>88);
        Expect(21,37,[42,45],adjust:_=>999999);
        Expect(19,0,[36918],ComboHighlightState.SupplicationReady,last:16460,active:false,adjust:_=>36919);
        Check(ComboHighlightStates.FromStatus(2693)==ComboHighlightState.DancerSymmetry,"Silken Symmetry");
        Check(ComboHighlightStates.FromStatus(3018)==ComboHighlightState.DancerFlow,"Flourishing Flow");
        Check(ComboHighlightStates.FromStatus(3647)==ComboHighlightState.Hindstung,"Viper venom mapping");
        Check(ComboHighlightStates.FromStatus(0)==ComboHighlightState.None,"Unknown status is ignored");
        Check(ComboHighlightStates.BasicArea(15995)==true && ComboHighlightStates.BasicArea(15992)==false,"Dancer proc preserves its action family");
        Check(ComboHighlightStates.BasicArea(34619)==true && ComboHighlightStates.BasicArea(34610)==false,"Viper family");
        var allocationCases = new (uint Job, ComboChainContext Context)[]
        {
            (22,new(75,true,75,true,false,ComboHighlightState.None)),
            (41,new(34606,true,34606,true,false,ComboHighlightState.Flankstung)),
            (41,new(34606,true,34606,true,false,ComboHighlightState.None)),
            (38,new(15989,true,15989,true,false,ComboHighlightState.DancerSymmetry|ComboHighlightState.DancerFlow)),
            (38,new(0,false,0,false,false,ComboHighlightState.Dancing,DanceStep:3)),
            (19,new(0,false,16460,true,false,ComboHighlightState.SupplicationReady)),
            (39,new(0,false,0,false,false,ComboHighlightState.Executioner)),
            (39,new(0,false,0,false,false,ComboHighlightState.Enshrouded,Lemure:3)),
            (35,new(0,false,7529,true,false,ComboHighlightState.None,ManaStacks:3)),
            (34,new(0,false,0,false,false,ComboHighlightState.Meikyo)),
            (31,new(0,false,0,false,false,ComboHighlightState.Overheated))
        };
        foreach(var sample in allocationCases)
        {
            for(int i=0;i<100;i++) catalog.FillNext(sample.Context,sample.Job,100,output,identity,allLit);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<10000;i++) catalog.FillNext(sample.Context,sample.Job,100,output,identity,allLit);
            Check(GC.GetAllocatedBytesForCurrentThread()==before,$"Job {sample.Job} contextual selection does not allocate per frame");
        }
        Console.WriteLine($"Passed {checks} contextual next-step checks across all 13 jobs and base classes, with every unrelated action lit.");
    }
}
