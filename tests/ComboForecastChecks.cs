using System.Text.Json;
using WayneComboTimer;

internal static class ComboForecastChecks
{
    internal static void Run(string? path)
    {
        if(path is null) throw new Exception("Forecast checks require Global action metadata.");
        int checks=0;
        var errors=new List<string>();
        void Check(bool condition,string message){checks++;if(!condition)errors.Add(message);}
        var catalog=new ComboHintCatalog(JsonSerializer.Deserialize<ComboActionData[]>(File.ReadAllText(path))!);
        uint[] result=new uint[8], current=new uint[8];
        Func<uint,uint> identity=static id=>id;
        Func<uint,bool> allLit=static _=>true;
        void Expect(uint job,ComboChainContext c,uint[] now,uint[] forecast,byte level=100,
            Func<uint,uint>? adjust=null,Func<uint,bool>? lit=null)
        {
            int present=catalog.FillNext(c,job,level,current,adjust??identity,lit??allLit);
            Check(current.Take(present).Order().SequenceEqual(now.Order()),
                $"Current step job={job} native={c.NativeAction}: expected [{string.Join(',',now)}], got [{string.Join(',',current.Take(present))}]");
            var original=c;
            int predicted=catalog.FillPreview(c,job,level,result,adjust??identity,lit??allLit);
            Check(result.Take(predicted).Order().SequenceEqual(forecast.Order()),
                $"FORECAST job={job} native={c.NativeAction} state={c.State}: current [{string.Join(',',now)}], expected AFTER [{string.Join(',',forecast)}], got [{string.Join(',',result.Take(predicted))}]");
            Check(c==original,"A forecast cannot mutate the actual observed context");
            foreach(uint id in result.Take(predicted))
                Check(catalog.TryGet(id,out var data)&&data.Available(job,level),"Future icons obey job/trait/level gates");
        }
        ComboChainContext At(uint action, bool area=false,ComboHighlightState state=ComboHighlightState.None) =>
            new(action,true,action,true,area,state);

        // Every existing job/base class: assertions distinguish LAST -> CURRENT -> AFTER CURRENT.
        // A test that merely lists today's glowing actions cannot satisfy these expected results.
        Expect(19,At(9),[15],[3539]);
        Expect(19,At(15),[3539],[16460]);
        Expect(19,At(7381,true),[16457],[7381]);
        Expect(1,At(9),[15],[21]);
        Expect(19,At(9),[15],[21],level:59);
        Expect(19,At(15),[21],[9],level:59);
        Expect(21,At(31),[37],[42,45]);
        Expect(21,At(37),[42,45],[31]); // Either finisher has the same next basic stage.
        Expect(21,At(41,true),[16462],[41]);
        Expect(3,At(31),[37],[42],level:26);
        Expect(32,At(3617),[3623],[3632]);
        Expect(32,At(3623),[3632],[3617]);
        Expect(32,At(3621,true),[16468],[3621]);
        Expect(37,At(16137),[16139],[16145]);
        Expect(37,At(16139),[16145],[16137]);
        Expect(37,At(16141,true),[16149],[16141]);
        Expect(22,At(75),[36954,36955],[36954,36955]); // Current branch not yet chosen: don't jump into one future path.
        Expect(22,At(36954),[25771],[3554]);
        Expect(22,At(25771),[3554],[36952]);
        Expect(22,At(36955),[25772],[3556]);
        Expect(22,At(3554),[36952],[16479]);
        Expect(22,At(25770,true),[7397],[16477]);
        Expect(22,At(7397,true),[16477],[25770]);
        Expect(4,At(75),[78,87],[78,87]);
        Expect(22,At(78),[84],[3554],level:56);
        Expect(30,At(2240),[2242],[2255,3563]);
        Expect(30,At(2242),[2255,3563],[2240]);
        Expect(30,At(2254,true),[16488],[2254]);
        Expect(29,At(2240),[2242],[2255],level:26);
        Expect(34,At(36963),[7478,7479,7480],[7478,7479,7480]);
        Expect(34,At(7478),[7481],[36963]);
        Expect(34,At(7479),[7482],[36963]);
        Expect(34,At(25780,true),[7484,7485],[25780]);
        Expect(39,At(24373),[24374],[24375]);
        Expect(39,At(24374),[24375],[24373]);
        Expect(39,At(24376,true),[24377],[24376]);
        Expect(31,At(7411),[7412],[7413]);
        Expect(31,At(7412),[7413],[7411]);
        Expect(31,At(7411),[2868],[2873],level:59);
        Expect(43,At(44879),[44883],[44885]);
        Expect(43,At(44883),[44885],[44879]);

        // The three user screenshots, including an unlit FUTURE icon while stage 2 is still on the hotbar.
        Expect(41,new(0,false,0,false,false,ComboHighlightState.None),[],[]);
        Expect(41,At(34606,state:ComboHighlightState.HonedSteel),[34608,34609],[34608,34609]);
        foreach(var example in new (ComboHighlightState State,uint Current,uint Future)[]
        {
            (ComboHighlightState.Flankstung,34608,34610),(ComboHighlightState.Flanksbane,34608,34611),
            (ComboHighlightState.Hindstung,34609,34612),(ComboHighlightState.Hindsbane,34609,34613)
        })
        {
            // Both stage-2 keys light; venom already identifies the third stage.
            Expect(41,At(34606,state:example.State|ComboHighlightState.HonedSteel),
                [example.Current],[example.Future],lit:id=>id is 34608 or 34609);
            Expect(41,At(34607,state:example.State|ComboHighlightState.HonedReavers),
                [example.Current],[example.Future],lit:id=>id is 34608 or 34609);
        }
        Expect(41,At(34608,state:ComboHighlightState.Hindstung),[34610,34611],[34610,34611]);
        Expect(41,At(34609,state:ComboHighlightState.Flanksbane),[34612,34613],[34612,34613]);
        Expect(41,At(34608,state:ComboHighlightState.Flankstung|ComboHighlightState.HonedReavers),[34610],[34607]);
        Expect(41,At(34609,state:ComboHighlightState.Hindsbane|ComboHighlightState.HonedSteel),[34613],[34606]);
        Expect(41,new(0,false,0,false,false,ComboHighlightState.HonedSteel|ComboHighlightState.Hindstung),[34606],[34609]);
        Expect(41,At(34614,true),[34616,34617],[34616,34617]);
        Expect(41,At(34614,true,ComboHighlightState.Grimhunters),[34616],[34618]);
        Expect(41,At(34615,true,ComboHighlightState.Grimskins),[34617],[34619]);
        Expect(41,At(34616,true,ComboHighlightState.Grimhunters|ComboHighlightState.HonedReavers),[34618],[34615]);
        Expect(41,At(34606,state:ComboHighlightState.Hindstung),[],[],level:19);
        Expect(41,At(34606,state:ComboHighlightState.Reawakened|ComboHighlightState.Flankstung),[],[]);
        Expect(41,new(0,false,0,false,false,ComboHighlightState.HonedSteel),[34606],[34606],level:4);
        int futureApiCalls=0;
        Func<uint,uint> currentOnly=id=>{if(id is 34610 or 34611 or 34612 or 34613)futureApiCalls++;return id;};
        Expect(41,At(34606,state:ComboHighlightState.Flanksbane),[34608],[34611],adjust:currentOnly);
        Check(futureApiCalls==0,"Do not query the live replacement/glow API as if a hypothetical future action was already on the hotbar");

        // DNC consumes the CURRENT proc before predicting. Future RNG cannot be fabricated.
        Expect(38,At(15989),[15990],[15990]);
        Expect(38,At(15989,state:ComboHighlightState.DancerSymmetry),[15991],[15990]);
        Expect(38,At(15989,state:ComboHighlightState.DancerFlow),[15992],[15990]);
        Expect(38,new(0,false,0,false,false,ComboHighlightState.DancerSymmetry),[15991],[15989]);
        Expect(38,At(15989,state:ComboHighlightState.DancerSymmetry|ComboHighlightState.DancerFlow),[15991,15992],[15991,15992]);
        Expect(38,At(15993,true,ComboHighlightState.DancerSymmetry),[15995],[15994]);
        Expect(38,new(0,false,0,false,false,ComboHighlightState.Dancing,DanceStep:1,DanceIndex:0,DanceNext:3),[15999],[16001]);
        Expect(38,new(0,false,0,false,false,ComboHighlightState.Dancing,DanceStep:2,DanceIndex:1),[16000],[16003]);
        Expect(38,new(0,false,0,false,false,ComboHighlightState.Dancing|ComboHighlightState.TechnicalDance,
            DanceStep:4,DanceIndex:3),[16002],[16004]);
        Expect(38,new(0,false,0,false,false,ComboHighlightState.Dancing,DanceStep:1),[15999],[15999]); // Unknown next step.
        Expect(38,new(0,false,0,false,false,ComboHighlightState.Dancing,DanceIndex:2),[16003],[16003]);

        // Started status/gauge chains forecast the following stage, not today's ready action again.
        Expect(19,new(0,false,3539,true,false,ComboHighlightState.AtonementReady),[16460],[36918]);
        Expect(19,new(0,false,16460,true,false,ComboHighlightState.SupplicationReady),[36918],[36919]);
        Expect(19,new(9,true,36918,true,false,ComboHighlightState.SepulchreReady),[36919],[15]);
        Expect(21,new(31,true,25753,true,false,ComboHighlightState.PrimalRuinationReady),[36925],[37]);
        Expect(32,new(3617,true,36928,true,false,ComboHighlightState.Delirium),[36929],[36930]);
        Expect(32,new(36929,true,36929,true,false,ComboHighlightState.Delirium),[36930],[3617]);
        Expect(37,new(0,false,0,false,false,ComboHighlightState.None,GunStep:1),[16147],[16150]);
        Expect(37,new(16137,true,0,false,false,ComboHighlightState.None,GunStep:2),[16150],[16139]);
        Expect(37,new(0,false,0,false,false,ComboHighlightState.None,GunStep:3),[36938],[36939]);
        Expect(37,new(0,false,0,false,false,ComboHighlightState.None,GunStep:4),[36939],[16137]);
        Expect(34,new(0,false,0,false,false,ComboHighlightState.Meikyo,MeikyoStacks:3),[7480,7481,7482],[7480,7481,7482]);
        Expect(34,new(0,false,0,false,false,ComboHighlightState.Meikyo,MeikyoStacks:1),[7480,7481,7482],[36963]);
        Expect(34,new(0,false,0,false,false,ComboHighlightState.Meikyo),[7480,7481,7482],[7480,7481,7482]);
        Expect(34,new(7477,true,25781,true,false,ComboHighlightState.None,Kaeshi:4),[25782],[7478,7479,7480]);
        Expect(39,new(24373,true,0,false,false,ComboHighlightState.SoulReaver|ComboHighlightState.EnhancedGibbet,
            SoulStacks:2),[24382],[24383]);
        Expect(39,new(24373,true,0,false,false,ComboHighlightState.SoulReaver|ComboHighlightState.EnhancedGallows,
            SoulStacks:1),[24383],[24374]);
        Expect(39,new(0,false,0,false,false,ComboHighlightState.Executioner|ComboHighlightState.EnhancedGibbet,
            ExecutionerStacks:2),[36970],[36971]);
        Expect(39,new(0,false,0,false,false,ComboHighlightState.SoulReaver|ComboHighlightState.EnhancedGibbet),
            [24382],[24382]); // Unreadable stack count does not mean zero.
        Expect(39,new(0,false,0,false,false,ComboHighlightState.Enshrouded|ComboHighlightState.EnhancedVoid,Lemure:3),
            [24395],[24396]);
        Expect(39,new(0,false,0,false,false,ComboHighlightState.Enshrouded|ComboHighlightState.EnhancedCross,Lemure:2),
            [24396],[24398]);
        Expect(39,new(0,false,0,false,false,ComboHighlightState.Enshrouded,Lemure:1),[24398],[24398]);
        Expect(31,new(7411,true,0,false,false,ComboHighlightState.Overheated,OverheatStacks:3),[36978],[36978]);
        Expect(31,new(7411,true,0,false,false,ComboHighlightState.Overheated,OverheatStacks:1),[36978],[7412]);
        Expect(31,new(7411,true,0,false,false,ComboHighlightState.Overheated),[36978],[36978]);
        Expect(31,new(7411,true,25788,true,false,ComboHighlightState.ExcavatorReady),[36981],[7412]);

        // RDM subtracts the CURRENT enchanted action's cost before choosing the future enchantment.
        Func<uint,uint> enchanted=id=>id==7512?7528u:id==7516?7529u:id;
        Expect(35,new(7527,true,7527,true,false,ComboHighlightState.None,ManaStacks:1,WhiteMana:30,BlackMana:30,ManaKnown:true),
            [7528],[7529],adjust:enchanted);
        Expect(35,new(7527,true,7527,true,false,ComboHighlightState.None,ManaStacks:1,WhiteMana:29,BlackMana:29,ManaKnown:true),
            [7528],[7516],adjust:enchanted);
        Expect(35,new(7527,true,7527,true,false,ComboHighlightState.None,ManaStacks:1,WhiteMana:0,BlackMana:0,
            SwordplayStacks:2,ManaKnown:true),[7528],[7529],adjust:enchanted);
        Expect(35,new(7527,true,7527,true,false,ComboHighlightState.None),[7528],[7528],adjust:enchanted);
        Expect(35,new(7528,true,7528,true,false,ComboHighlightState.None,ManaStacks:2,WhiteMana:20,BlackMana:20,ManaKnown:true),
            [7529],[7525,7526],adjust:enchanted);
        Expect(35,new(45960,true,45960,true,false,ComboHighlightState.None,ManaStacks:1,WhiteMana:30,BlackMana:30,ManaKnown:true),
            [45961],[45962],adjust:id=>id==7512?45961u:id);
        Expect(35,new(7527,true,7527,true,false,ComboHighlightState.None,ManaStacks:1,SwordplayStacks:1,ManaKnown:true),
            [7528],[7516],adjust:enchanted);
        Expect(35,new(0,false,7529,true,false,ComboHighlightState.None,ManaStacks:3),[7525,7526],[16530]);
        Expect(35,At(7525),[16530],[25858]);
        Expect(35,At(16530),[25858],[25858]);
        Expect(35,new(0,false,7530,true,true,ComboHighlightState.None,ManaStacks:1,WhiteMana:40,BlackMana:40,ManaKnown:true),
            [37002],[37003],adjust:id=>id==7513?37002u:id);

        // Idle, expired chain, output bounds, stale status, hostile replacement and unsupported job.
        foreach(uint job in new uint[]{19,21,32,37,22,30,34,39,31,38,35,41,43})
            Expect(job,new(0,false,0,false,false,ComboHighlightState.None),[],[]);
        Expect(22,At(36954),[25771],[3554],adjust:_=>36952);
        Expect(21,At(31),[37],[42,45],adjust:_=>999999);
        Expect(20,At(53),[],[]);
        Check(catalog.FillPreview(At(34606,state:ComboHighlightState.Flankstung),41,100,Span<uint>.Empty,identity,allLit)==0,
            "Empty output is safe");
        Span<uint> one=stackalloc uint[1];
        int bounded=catalog.FillPreview(At(31),21,100,one,identity,allLit);
        Check(bounded==1 && one[0] is 42 or 45,"Projection respects caller capacity");

        var allocationCases=new (uint Job,ComboChainContext Context)[]
        {
            (19,At(9)),(21,At(31)),(32,At(3617)),(37,At(16137)),(22,At(36954)),
            (30,At(2240)),(34,At(7478)),(39,At(24373)),(31,At(7411)),
            (38,At(15989,state:ComboHighlightState.DancerSymmetry)),(35,At(7525)),
            (41,At(34606,state:ComboHighlightState.Hindsbane)),(43,At(44879)),
            (41,At(34606)),(34,new(0,false,0,false,false,ComboHighlightState.Meikyo,MeikyoStacks:3))
        };
        foreach(var sample in allocationCases)
        {
            for(int i=0;i<100;i++) catalog.FillPreview(sample.Context,sample.Job,100,result,identity,allLit);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<10000;i++) catalog.FillPreview(sample.Context,sample.Job,100,result,identity,allLit);
            Check(GC.GetAllocatedBytesForCurrentThread()==before,$"Job {sample.Job} forecast/fallback path allocates nothing per repeated update");
        }
        if(errors.Count>0) throw new Exception(string.Join(Environment.NewLine,errors));
        Console.WriteLine($"Passed {checks} LAST -> CURRENT -> AFTER-CURRENT forecast checks for all 13 jobs, three Viper screenshots, proc/stack consumption, uncertainty and zero-allocation paths.");
    }
}
