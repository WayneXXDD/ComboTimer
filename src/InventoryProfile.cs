using System.Text.Json;

namespace WayneComboTimer;

internal sealed record InventoryProfile(List<uint> Items,bool Quality)
{
    internal static InventoryProfile Read(string directory)
    {
        JsonElement Part(string name)
        {
            using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,name+".json")));
            return doc.RootElement.Clone();
        }
        var q=Part("m_e7abd129").GetProperty("IsSubmitHQItem").GetBoolean();
        return new(DiscardList(directory),q);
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
