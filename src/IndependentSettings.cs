namespace WayneComboTimer;

[Serializable]
public sealed class IndependentSettings
{
    public HashSet<int> Enabled { get; set; } = [];
    public List<uint> Discard { get; set; } = [];
    public List<byte> Order { get; set; } = Enumerable.Range(0,24).Select(i => (byte)i).ToList();
    public bool MarkChests = true, MarkCarrots = true, MarkSurvey = true, MarkFates = true, MarkCe = true;
    public bool OpenChest, Dismount, Interrupt = true;
    public bool ShowInfoButtons = true, FaceRage, ReplaceRage, FillSets, IncludePartialSets, DragActions = true;
    public bool WorldEvents;
    public bool? DismountCe, DismountFate;
    internal bool ArriveCe => DismountCe ?? Dismount;
    internal bool ArriveFate => DismountFate ?? Dismount;
    public bool TravelToGate = true;
    public float Range = 5;
}

internal static class IndependentRules
{
    internal static bool WithinEventRange(System.Numerics.Vector3 player,System.Numerics.Vector3 marker) =>
        System.Numerics.Vector3.DistanceSquared(player,marker)<=300f*300f;
    internal static bool ShowEvents(bool optedIn,bool combat,uint zone) => optedIn && !combat && Island(zone);
    internal static (int Column,int Row,int RowLength) Grid(int index,int count) =>
        (index%5,index/5,Math.Min(5,count-index/5*5));
    internal static bool IslandMenu(uint origin,uint dest,bool active,bool prompt) =>
        origin==1278 && dest is 1018 or 1093 && active && !prompt;
    internal static readonly int[] Group = [32,37,38,39,40,41];
    internal static bool SetGroup(HashSet<int> enabled, bool on, Func<int,bool> blocked)
    {
        if (on && Group.Any(blocked)) return false;
        if (on) enabled.UnionWith(Group);
        else enabled.ExceptWith(Group);
        return true;
    }
    internal static bool IsRage(uint zone,bool enabled,nint actor,nint local,uint type,uint id)=>
        enabled && actor!=0 && actor==local && Island(zone) && type==1 && id==41593;
    internal static bool Island(uint id) => id is 1252 or 1346;
    internal readonly record struct Gate(uint Zone,uint Content,System.Numerics.Vector3 Point);
    internal static uint Hub(uint zone)=>zone switch {1278=>1185,915=>759,886=>418,_=>zone};
    internal static int Planet(uint zone) => zone switch {1237=>0,1291=>1,1310=>2,1319=>3,_=>-1};
    internal static bool GateNpc(uint zone,uint id) => zone switch {
        135=>id==1043621,628=>id==1024517,915=>id==1032080,886=>id==1031694,
        959=>id==1052581,1278=>id==1053611,1237=>id==1052624,1291=>id==1052625,
        1310=>id==1052644,1319=>id==1056818,_=>true};
    internal static bool Exact(string text,string expected) =>
        !string.IsNullOrWhiteSpace(expected) && text.Trim().Equals(expected.Trim(),StringComparison.Ordinal);
    internal static bool RetryNpc(long elapsed,int attempts,bool selected,bool busy) =>
        elapsed>=5000 && attempts is 1 or 2 && !selected && !busy;
    internal static int IslandOption(string[] options,string journey,string yes,string no,bool confirming)
    {
        if(confirming)
            return options.Length==2 && ExactOption(options,no)>=0 && !Exact(yes,no)
                ? ExactOption(options,yes) : -1;
        if(string.IsNullOrWhiteSpace(journey)) return -1;
        int found=-1;
        for(int i=0;i<options.Length;i++)
        {
            if(!options[i].Trim().Equals(journey.Trim(),StringComparison.OrdinalIgnoreCase)) continue;
            if(found>=0) return -1;
            found=i;
        }
        return found;
    }
    internal static int ExactOption(string[] options,string expected)
    {
        int index=-1;
        for(int i=0;i<options.Length;i++)
            if(Exact(options[i],expected)){if(index>=0) return -1;index=i;}
        return index;
    }
    internal static bool ExpectedZone(uint source,uint hub,uint gate,uint actual)=>
        gate!=0 && (actual==0 || actual==source || actual==hub || actual==gate);
    internal static Gate Route(string key) => key switch
    {
        "ocn" or "ocs" => new(1278,key=="ocn"?1093u:1018u,new(-77.928f,4.99f,-15.365f)),
        "bozja" or "zadnor" => new(915,key=="bozja"?735u:778u,new(-29.8f,-.4f,-34.4f)),
        "anemos" or "pagos" or "pyros" or "hydatos" => new(628,key switch {"anemos"=>283u,"pagos"=>581u,"pyros"=>598u,_=>639u},new(-133.1f,-5,149.3f)),
        "diadem" => new(886,753,new(-18.6f,-16,139)),
        "ardorum" or "phaenna" or "oizys" or "auxesia" => new(959,key switch {"ardorum"=>1237u,"phaenna"=>1291u,"oizys"=>1310u,_=>1319u},new(25.691f,-137.438f,-411.295f)),
        "island" => new(135,1,new(174.1f,14.1f,667.6f)),
        _=>default
    };
    internal static bool CanEnter(uint territory, bool busy, bool dialog, bool combat,uint origin=1278) =>
        origin!=0 && territory == origin && !busy && !dialog && !combat;
    internal static bool CanDiscard(uint id, bool plain, bool inSet, IReadOnlyCollection<uint> allowed) =>
        plain && !inSet && id is > 0 and < 500000 && allowed.Contains(id);
    internal static IEnumerable<ushort> SelectParts(uint[] parts,Dictionary<uint,ushort> stored,bool partial)
    {
        if(!partial && parts.Any(id=>id!=0 && !stored.ContainsKey(id))) yield break;
        foreach(uint id in parts)
            if(id!=0 && stored.TryGetValue(id,out var index)) yield return index;
    }
    internal static bool NeedsPart(uint slot,uint normal,uint high)=>slot==9999 && (normal!=0 || high!=0);
    internal static IEnumerable<uint> ResolveStores(uint root,Dictionary<uint,List<uint>> children,HashSet<uint> stores)
    {
        var seen=new HashSet<uint>();
        var queue=new Queue<uint>();
        queue.Enqueue(root);
        while(queue.TryDequeue(out var id))
        {
            if(!seen.Add(id)) continue;
            if(stores.Contains(id)) yield return id;
            if(children.TryGetValue(id,out var more)) foreach(var child in more) queue.Enqueue(child);
        }
    }
    internal static bool ConfirmGate(string prompt,string expected)=>
        !string.IsNullOrWhiteSpace(expected) && prompt.Contains(expected,StringComparison.OrdinalIgnoreCase);
    internal static int Match(string[] options, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return -1;
        int index = -1;
        for(int i=0;i<options.Length;i++)
            if (options[i].Contains(name, StringComparison.OrdinalIgnoreCase))
            {
                if (index >= 0) return -1;
                index = i;
            }
        return index;
    }
}

internal static class ShopNote
{
    internal static byte[] Append(byte[] original,string summary,bool hidden)
    {
        if(string.IsNullOrEmpty(summary) || original.Length>8192) return [];
        var content=System.Text.Encoding.UTF8.GetBytes(summary);
        if(original.AsSpan().EndsWith(content)) return [];
        return hidden || original.Length==0 ? content : [..original,10,..content];
    }
}
