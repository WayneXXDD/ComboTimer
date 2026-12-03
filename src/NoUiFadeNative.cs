using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

internal sealed unsafe class NoUiFadeNative : IDisposable
{
    private delegate void Draw(AtkUnitBase* self);
    private delegate nint White();
    // Both event prologues consume RCX, EDX and R8D. Keep all arguments when forwarding.
    private delegate nint EventFade(nint self, int a, int b);
    private readonly RoutineHookLifetime lifetime = new();
    private Hook<Draw> draw = null!;
    private Hook<White> whiteIn = null!, whiteOut = null!;
    private Hook<EventFade> eventIn = null!, eventOut = null!;
    internal volatile bool Active;
    internal void Initialize(RoutineNativeSupport memory, IGameInteropProvider interop)
    {
        draw = RoutineNativeSupport.Hook<Draw>(lifetime,interop,memory.Function(RoutineSignatures.FadeFadeMiddleBackDraw),DrawFade);
        whiteIn = RoutineNativeSupport.Hook<White>(lifetime,interop,memory.Function(RoutineSignatures.FadeWhiteFadeIn),WhiteIn);
        whiteOut = RoutineNativeSupport.Hook<White>(lifetime,interop,memory.Function(RoutineSignatures.FadeWhiteFadeOut),WhiteOut);
        eventIn = RoutineNativeSupport.Hook<EventFade>(lifetime,interop,memory.Function(RoutineSignatures.FadeEventFadeIn),EventIn);
        eventOut = RoutineNativeSupport.Hook<EventFade>(lifetime,interop,memory.Function(RoutineSignatures.FadeEventFadeOut),EventOut);
        lifetime.Enable();
    }
    private void DrawFade(AtkUnitBase* self) { if (!Active) draw.Original(self); }
    private nint WhiteIn() => Active ? 0 : whiteIn.Original();
    private nint WhiteOut() => Active ? 0 : whiteOut.Original();
    private nint EventIn(nint self, int a, int b) => Active ? 0 : eventIn.Original(self,a,b);
    private nint EventOut(nint self, int a, int b) => Active ? 0 : eventOut.Original(self,a,b);
    public void Dispose() { Active = false; lifetime.Dispose(); }
}
