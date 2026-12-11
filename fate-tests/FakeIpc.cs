using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace Dalamud.Plugin
{
    public interface IDalamudPluginInterface
    {
        ICallGateSubscriber<R> GetIpcSubscriber<R>(string name);
        ICallGateSubscriber<T, R> GetIpcSubscriber<T, R>(string name);
        ICallGateSubscriber<T1, T2, R> GetIpcSubscriber<T1, T2, R>(string name);
        ICallGateSubscriber<T1, T2, T3, R> GetIpcSubscriber<T1, T2, T3, R>(string name);
        ICallGateSubscriber<T1, T2, T3, T4, R> GetIpcSubscriber<T1, T2, T3, T4, R>(string name);
    }

    internal sealed class FakeIpc : IDalamudPluginInterface
    {
        internal Dictionary<string, Func<object?[], object?>> Handlers { get; } = [];
        private object? Call(string name, params object?[] values) =>
            Handlers.TryGetValue(name, out var handle) ? handle(values) : throw new IpcError();

        public ICallGateSubscriber<R> GetIpcSubscriber<R>(string name) => new Gate<R>(values => Call(name, values));
        public ICallGateSubscriber<T, R> GetIpcSubscriber<T, R>(string name) => new Gate<T, R>(values => Call(name, values));
        public ICallGateSubscriber<T1, T2, R> GetIpcSubscriber<T1, T2, R>(string name) => new Gate<T1, T2, R>(values => Call(name, values));
        public ICallGateSubscriber<T1, T2, T3, R> GetIpcSubscriber<T1, T2, T3, R>(string name) => new Gate<T1, T2, T3, R>(values => Call(name, values));
        public ICallGateSubscriber<T1, T2, T3, T4, R> GetIpcSubscriber<T1, T2, T3, T4, R>(string name) => new Gate<T1, T2, T3, T4, R>(values => Call(name, values));
    }
}

namespace Dalamud.Plugin.Ipc
{
    public interface ICallGateSubscriber<R> { R InvokeFunc(); void InvokeAction(); }
    public interface ICallGateSubscriber<T, R> { R InvokeFunc(T input); }
    public interface ICallGateSubscriber<T1, T2, R> { void InvokeAction(T1 first, T2 second); }
    public interface ICallGateSubscriber<T1, T2, T3, R> { R InvokeFunc(T1 first, T2 second, T3 third); }
    public interface ICallGateSubscriber<T1, T2, T3, T4, R> { R InvokeFunc(T1 first, T2 second, T3 third, T4 fourth); }

    internal sealed class Gate<R>(Func<object?[], object?> call) : ICallGateSubscriber<R>
    {
        public R InvokeFunc() => (R)call([])!;
        public void InvokeAction() => call([]);
    }

    internal sealed class Gate<T, R>(Func<object?[], object?> call) : ICallGateSubscriber<T, R>
    {
        public R InvokeFunc(T input) => (R)call([input])!;
    }

    internal sealed class Gate<T1, T2, R>(Func<object?[], object?> call) : ICallGateSubscriber<T1, T2, R>
    {
        public void InvokeAction(T1 first, T2 second) => call([first, second]);
    }

    internal sealed class Gate<T1, T2, T3, R>(Func<object?[], object?> call) : ICallGateSubscriber<T1, T2, T3, R>
    {
        public R InvokeFunc(T1 first, T2 second, T3 third) => (R)call([first, second, third])!;
    }

    internal sealed class Gate<T1, T2, T3, T4, R>(Func<object?[], object?> call) : ICallGateSubscriber<T1, T2, T3, T4, R>
    {
        public R InvokeFunc(T1 first, T2 second, T3 third, T4 fourth) => (R)call([first, second, third, fourth])!;
    }
}

namespace Dalamud.Plugin.Ipc.Exceptions
{
    public sealed class IpcError : Exception;
}
