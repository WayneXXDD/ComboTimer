namespace WayneComboTimer;

internal interface IRoutineHook : IDisposable
{
    void Enable();
    void Disable();
}

// Hook construction/activation is transactional. Cleanup attempts every member, including after failure.
internal sealed class RoutineHookLifetime : IDisposable
{
    private readonly List<IRoutineHook> hooks = [];
    internal void Add(IRoutineHook hook) => hooks.Add(hook);
    internal void Enable()
    {
        try { foreach (var hook in hooks) hook.Enable(); }
        catch (Exception start)
        {
            try { Dispose(); }
            catch (Exception cleanup) { throw new AggregateException(start, cleanup); }
            throw;
        }
    }
    public void Dispose()
    {
        var errors = new List<Exception>();
        for (int i = hooks.Count - 1; i >= 0; i--)
        {
            var hook = hooks[i];
            try { hook.Disable(); } catch (Exception error) { errors.Add(error); }
            try { hook.Dispose(); hooks.RemoveAt(i); } catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count != 0) throw new AggregateException("Could not release every routine hook.", errors);
    }
}

internal static class LuaRegistration
{
    internal static long Resolve(byte[] code, long start, string name,
        Func<long,string?> readName, Func<long,bool> isCode)
    {
        var matches = new HashSet<long>();
        for (int i = 0; i + 7 <= code.Length; i++)
        {
            // RegisterFunction(state, index, R8=name, R9=function), as used by the source helper.
            if (code[i] != 0x4c || code[i+1] != 0x8d || code[i+2] != 0x05) continue;
            long text = start + i + 7 + BitConverter.ToInt32(code, i+3);
            if (!string.Equals(readName(text), name, StringComparison.Ordinal)) continue;
            for (int p = i - 1; p >= Math.Max(0,i-100); p--)
            {
                if (p+7 > code.Length || code[p] != 0x4c || code[p+1] != 0x8d || code[p+2] != 0x0d) continue;
                long function = start+p+7+BitConverter.ToInt32(code,p+3);
                if (isCode(function)) matches.Add(function);
                break;
            }
        }
        return matches.Count == 1 ? matches.Single() :
            throw new InvalidOperationException("Lua registration was missing or ambiguous: " + name);
    }
}
