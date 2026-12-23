using System.Reflection;
using System.Diagnostics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

if (args.Length != 4) throw new ArgumentException("assembly sdk-directory snapshot baseline|candidate");
var sdk = Path.GetFullPath(args[1]);
var snapshot = args[2];
bool baseline = args[3] == "baseline";
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var file = Path.Combine(sdk, new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(file) ? Assembly.LoadFrom(file) : null;
};

var plugin = Assembly.LoadFrom(Path.GetFullPath(args[0]));
Type PluginType(string name) => plugin.GetType("WayneComboTimer." + name, throwOnError: true)
    ?? throw new TypeLoadException(name);
var config = PluginType("Configuration");
var load = config.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)
    ?? throw new MissingMethodException("Load");
var pi = (SettingsHost)DispatchProxy.Create(load.GetParameters()[0].ParameterType, typeof(SettingsHost));
var metadata = new HashSet<string> { "IntegrationImported", "DrImportComplete", "DrImportMessage", "ImportComplete", "ImportMessage" };
JObject Load(JObject? raw, bool expectSave)
{
    pi.Value = raw?.ToObject(config);
    pi.Writes = 0;
    object?[] arguments = baseline ? [pi, null] : [pi];
    var result = load.Invoke(null, arguments) ?? throw new InvalidOperationException("Null settings");
    if (pi.Writes != (expectSave ? 1 : 0) || (expectSave && !ReferenceEquals(result, pi.Value)))
        throw new InvalidOperationException("Unexpected config write");
    var actual = JObject.FromObject(result);
    var retired = actual.Descendants().OfType<JProperty>().Where(p => metadata.Contains(p.Name)).ToList();
    if (retired.Count != (baseline ? 11 : 0)) throw new InvalidOperationException("Unexpected migration fields");
    foreach (var field in retired) field.Remove();
    return actual;
}

var sample = JObject.Parse("""
{
  "Version":5, "IntegrationImported":true, "FontSize":17, "OffsetX":-129, "OffsetY":-10,
  "MovementSpeed":{"Enabled":false,"NotifyChat":true,"ExcludedTerritories":[100,200,300]},
  "CameraZoom":{"Enabled":true,"MaxDistance":70,"MinDistanceEnabled":true,"MinDistance":2.3,"Fov":1.1},
  "Panel":{"CompactView":true,"Favorites":15032385537,"Theme":1,"Opacity":74},
  "Independent":{"Enabled":[33,34,35,36],"Discard":[123,444,777],"FillSets":true,"IncludePartialSets":true},
  "NextCombo":{"IconAnchor":{"X":-88,"Y":-83},"IconSize":36,"CountdownOffset":{"X":-129,"Y":-10}},
  "EnemyHp":{"DecimalPlaces":1,"UseActualHp":true,"OffsetY":-4,"Size":1.2},
  "EnemyDebuffs":{"GroupX":124,"Scale":1.079,"IconWidth":18},
  "PersonalDebuffs":{"Scale":1.72},
  "Distance":{"DistanceWidgetConfigs":[{"TextPosition":{"X":-200,"Y":30},"FontSize":17},{"ApplicableTargetType":2}]},
  "Ping":{"MonitorPosition":{"X":205,"Y":307},"GraphPosition":{"X":405,"Y":607},"FontScale":19},
  "Fps":{"HistorySnapshotCount":173,"AlternativeFPSLabel":false},
  "ObjectScale":{"Enabled":true,"LegacyDrMode":true,"DrImportComplete":true,"DrImportMessage":"old",
    "Rules":[{"Value":"456","Scale":0.4,"Note":"測試","Enabled":false},{"Value":"457","Scale":0.3}]},
  "Ime":{"Enabled":true,"Scale":1.8,"ImportComplete":true,"ImportMessage":"old"},
  "RoutineTools":{"Repair":{"Enabled":true,"RepairThreshold":33,"ImportComplete":true},
    "PartyFinder":{"PageSize":95,"Enabled":true,"ImportComplete":true},
    "Cutscene":{"Enabled":true,"WhitelistZones":[120,234],"BlacklistZones":[330],"ImportMessage":"old"}},
  "FateFarm":{"Support":{"SubmitItems":true,"SubmitHighQuality":true},"ExcludedFates":[240,405]}
}
""");
var all = new JArray();
for (int mask = 0; mask < 128; mask++)
{
    sample["Modules"] = new JArray(Enumerable.Range(0,7).Select(i => (mask & 1<<i) != 0));
    var actual = Load(sample, false);
    if (!JToken.DeepEquals(actual["Modules"], sample["Modules"])) throw new InvalidDataException("Switch mismatch");
    all.Add(actual);
    if (!baseline)
    {
        // A previous failed import or a removed flag cannot authorize another read.
        sample["IntegrationImported"] = false;
        if (!JToken.DeepEquals(actual, Load(sample,false)) || !JToken.DeepEquals(actual, Load(actual, false)))
            throw new InvalidDataException("Settings changed on reload");
        sample["IntegrationImported"] = true;
    }
}
all.Add(Load(JObject.Parse("""{"Version":5,"IntegrationImported":true}"""),false));
all.Add(Load(JObject.Parse("""{"Version":4,"IntegrationImported":true,"Modules":[false,true],"Independent":{"Enabled":[32,33,35,40],"Discard":[157]},"OffsetX":23}"""),true));
all.Add(Load(JObject.Parse("""{"Version":5,"IntegrationImported":true,"Modules":null,"Distance":null,"Independent":null,"Ime":null,"Panel":null}"""),false));
if (!baseline && !JToken.DeepEquals(all[128], Load(null,true))) throw new InvalidDataException("Fresh defaults mismatch");

var modeType = PluginType("EnemyHpSettings");
var hp = Activator.CreateInstance(modeType) ?? throw new InvalidOperationException();
var mode = modeType.GetProperty("DisplayMode") ?? throw new MissingMemberException();
var decimals = modeType.GetProperty("DecimalPlaces") ?? throw new MissingMemberException();
var fn = PluginType("DisplayRules").GetMethod("HpLabel", BindingFlags.Static | BindingFlags.NonPublic)
    ?? throw new MissingMethodException();
var label = fn.CreateDelegate(ExpressionType());
Type ExpressionType() => typeof(Func<,,,,,>).MakeGenericType(typeof(double),typeof(uint?),typeof(uint?),modeType,typeof(bool),typeof(string));
var labels = new JArray();
foreach (int m in new[] {0,1,2,3,99})
foreach (int precision in new[] {-1,0,1,2,3})
foreach (bool precise in new[] {false,true})
foreach (double fraction in new[] { -1,0,0.04,0.09,1,54.65,99,99.94,99.95,99.996,100,110,double.NaN })
foreach (uint? value in new uint?[] { null,0,84721,uint.MaxValue })
foreach (uint? max in new uint?[] { null,0,987654 })
{
    mode.SetValue(hp,Enum.ToObject(mode.PropertyType,m));
    decimals.SetValue(hp,precision);
    labels.Add(label.DynamicInvoke(fraction,value,max,hp,precise));
}
all.Add(labels);
if (baseline) File.WriteAllText(snapshot,all.ToString(Formatting.None));
else
{
    // Compare exactly what would reach disk, including numeric precision. A parsed JSON
    // double and a native single-precision value can have different in-memory representations.
    string before = File.ReadAllText(snapshot);
    string after = all.ToString(Formatting.None);
    if (!string.Equals(before, after, StringComparison.Ordinal))
    {
        int i = 0;
        while (i < before.Length && i < after.Length && before[i] == after[i]) i++;
        static string Context(string s, int i) => s[Math.Max(0,i-40)..Math.Min(s.Length,i+40)];
        throw new InvalidDataException($"Serialized mismatch at {i}: {Context(before,i)} vs {Context(after,i)}");
    }
    var parsed = JArray.Parse(before);
    var native = (JObject)all[0];
    var memoryDifference = native.Descendants().OfType<JValue>().FirstOrDefault(v =>
        !JToken.DeepEquals(v, parsed.SelectToken(v.Path)));
    if (memoryDifference != null)
        Console.WriteLine($"JSON roundtrip type diagnostic: {memoryDifference.Path}, {memoryDifference.Value?.GetType().Name} vs {parsed.SelectToken(memoryDifference.Path)?.ToObject<object>()?.GetType().Name}.");
    Console.WriteLine($"Exact saved JSON matched ({before.Length} characters).");
    Console.WriteLine($"Parity passed for 131 saved profiles, fresh defaults, reloads and {labels.Count} HP strings.");
}

// Compile a strongly typed delegate outside the measurement loop.
var bench = typeof(Perf).GetMethod(nameof(Perf.Measure))?.MakeGenericMethod(modeType)
    ?? throw new MissingMethodException();
mode.SetValue(hp, Enum.ToObject(mode.PropertyType, 0));
decimals.SetValue(hp,1);
bench.Invoke(null,[label,hp,args[3]]);

public class SettingsHost : DispatchProxy
{
    public object? Value;
    public int Writes;
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name == "GetPluginConfig") return Value;
        if (method?.Name == "SavePluginConfig" && args is [var value]) { Value = value; Writes++; return null; }
        throw new InvalidOperationException($"Unexpected external call {method?.Name}");
    }
}

public static class Perf
{
    public static void Measure<T>(Func<double,uint?,uint?,T,bool,string> label, T settings, string version)
    {
        int Run(int count)
        {
            int result = 0;
            for (int i=0;i<count;i++) result+=label(56.8+i%40,(uint)(123456+i),999999,settings,true).Length;
            return result;
        }
        Run(20000);
        var ticks = new double[5];
        long total=0;
        for(int round=0;round<ticks.Length;round++)
        {
            var bytes=GC.GetAllocatedBytesForCurrentThread();
            var start=Stopwatch.GetTimestamp();
            int checksum=Run(100000);
            ticks[round]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            total+=GC.GetAllocatedBytesForCurrentThread()-bytes;
            if(checksum!=500000) throw new InvalidDataException("Benchmark output changed");
        }
        Array.Sort(ticks);
        Console.WriteLine($"HP label {version}, 100000 calls: median {ticks[2]:F2} ms, {total/5} allocated bytes.");
    }
}
