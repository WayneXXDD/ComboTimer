namespace WayneComboTimer;

[Serializable]
public sealed class IndependentSettings
{
    public HashSet<int> Enabled { get; set; } = [];
    public List<uint> Discard { get; set; } = [];
    public bool FillSets, IncludePartialSets;
    internal void Migrate(PanelPreferences panel)
    {
        Enabled ??= [];
        Discard ??= [];
        foreach(int id in new[]{32,37,38,39,40,41})
        {
            Enabled.Remove(id);
            panel.Favorites &= ~(1L << id);
        }
    }
}

internal static class IndependentRules
{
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
