using System.Text.Json;

namespace WayneComboTimer;

internal sealed record IslandProfile(IndependentSettings Options,bool Quality)
{
    internal static IslandProfile Read(string directory)
    {
        JsonElement Part(string name)
        {
            using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,name+".json")));
            return doc.RootElement.Clone();
        }
        var a=Part("m_2776b38a");
        var j=Part("m_a3f904ad");
        var q=Part("m_e7abd129").GetProperty("IsSubmitHQItem").GetBoolean();
        var order=j.GetProperty("AddonSupportJobOrder").EnumerateArray().Select(x=>x.GetByte()).ToList();
        if(!order.Order().SequenceEqual(Enumerable.Range(0,24).Select(i=>(byte)i))) throw new InvalidDataException();
        bool Flag(string key)=>a.GetProperty(key).GetBoolean();
        return new(new IndependentSettings {
            MarkCarrots=Flag("IsEnabledHighlightCarrot"), MarkFates=Flag("IsEnabledHighlightFATE"),
            MarkChests=Flag("IsEnabledHighlightTreasure"),MarkCe=Flag("IsEnabledHighlightCE"),
            MarkSurvey=Flag("IsEnabledHighlightSurveyPoint"),OpenChest=Flag("IsEnabledAutoOpenTreasure"),
            DismountCe=Flag("IsEnabledDismountCE"), DismountFate=Flag("IsEnabledDismountFATE"),
            Interrupt=Flag("InterruptPathfindingOnMovementInput"), Order=order,
            ShowInfoButtons=Flag("IsEnabledModifyInfoHUD"),FaceRage=Flag("IsEnabledBerserkerRageAutoFace"),ReplaceRage=Flag("IsEnabledBerserkerRageReplace"),
            DragActions=j.GetProperty("AddonIsDragRealAction").GetBoolean(),
            Range=Math.Clamp(a.GetProperty("DistanceToAutoOpenTreasure").GetSingle(),1,5),
            Discard=DiscardList(directory)
        },q);
    }
    internal static uint[] LoadIds(JsonElement root)=>root.GetProperty("DiscardGroups").EnumerateArray()
        .Where(g=>g.GetProperty("Behaviour").GetInt32()==0)
        .SelectMany(g=>g.GetProperty("Items").EnumerateArray()).Select(i=>i.GetUInt32())
        .Where(i=>i is >0 and <500000).Distinct().ToArray();
    internal static List<uint> DiscardList(string directory)
    {
        using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,"m_86514dc6.json")));
        return [..LoadIds(doc.RootElement)];
    }
}
