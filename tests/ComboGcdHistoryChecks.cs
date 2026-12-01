using WayneComboTimer;

internal static class ComboGcdHistoryChecks
{
    internal static void Run()
    {
        int checks=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var history=new ComboGcdHistory();
        Check(!history.Recent(0),"Empty history");
        history.Observe(9,true,.1f,2.5f,false,1);
        Check(history.Last==9 && history.Revision==1 && history.Recent(1),"Executed instant GCD is observed");
        history.Observe(9,true,.5f,2.5f,false,1.4);
        Check(history.Revision==1,"Repeated frames do not refresh action age");
        Check(history.Recent(30.99) && !history.Recent(31) && !history.Recent(0),"History expires and rejects backward time");
        history.Observe(15,true,.1f,2.5f,false,4);
        Check(history.Last==15 && history.Revision==2,"Next GCD replaces the former context");
        history.Observe(15,true,2f,2.5f,false,6);
        history.Observe(15,true,.1f,2.5f,false,7);
        Check(history.Revision==3 && history.Recent(7),"Repeating the same GCD is detected by its recast reset");
        history.Observe(15,false,2.5f,2.5f,false,9.5);
        history.Observe(15,true,.1f,2.5f,false,10);
        Check(history.Revision==4,"Same GCD after idle is detected");
        history.Reset();
        Check(history.Last==0 && history.Revision==0 && !history.Recent(10),"Job/death/logout reset clears the action and its age");
        history.Observe(25781,true,.1f,2.5f,true,11);
        Check(history.Last==0,"A currently casting action is not marked as executed");
        history.Observe(25781,true,.8f,2.5f,true,11.7);
        history.Observe(25781,true,1.3f,2.5f,false,12.2);
        Check(history.Last==25781 && history.Revision==1,"Cast end is observed; planner separately requires actual follow-up state");
        history.Reset();
        foreach(var input in new (uint Action,float Elapsed,float Total,double Now)[]
        {
            (0,.1f,2.5f,1),(9,float.NaN,2.5f,1),(9,.1f,float.NaN,1),
            (9,.1f,0,1),(9,-1,2.5f,1),(9,.1f,60,1),(9,.1f,2.5f,double.NaN)
        })
        {
            history.Observe(input.Action,true,input.Elapsed,input.Total,false,input.Now);
            Check(history.Last==0,"Invalid/unknown cooldown cannot create a next-combo context");
        }
        for(int i=0;i<100;i++) history.Observe(9,true,.1f,2.5f,false,1);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) history.Observe(9,true,.1f,2.5f,false,1);
        Check(GC.GetAllocatedBytesForCurrentThread()==before,"History sampling allocates nothing per frame");
        Console.WriteLine($"Passed {checks} read-only GCD observation, cast, repeated-action, expiry and reset checks.");
    }
}
