using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace WayneComboTimer;

// Six interception points from AutoTalkSkip, including the FDR TalkSubtitle path.
internal sealed unsafe class TalkSkipNative : IDisposable
{
    private delegate AtkValue* ReceiveDialogue(AtkModuleInterface.AtkEventInterface* self, AtkValue* result, AtkValue* values, uint count);
    private delegate void HandleDialogue(DialogueCallback* callback, int count, byte** text);
    private delegate void ShortTalk(EventSceneModule* self, nint target, nint text, nint name, float duration, int a, int b, byte voice);
    private delegate void SchedulerTalk(SchedulerControl* control, nint line, nint text, nint target, nint result);
    private delegate void SchedulerCommand(AtkModuleInterface.AtkEventInterface* self, int command, AtkValue* values, uint count, uint unknown);
    private delegate ushort OpenTalk(AgentCutscene* self, uint count, AtkValue* values, AtkModuleInterface.AtkEventInterface* events, ulong kind);
    private readonly RoutineHookLifetime lifetime = new();
    private Hook<HandleDialogue> dialogue = null!;
    private Hook<ShortTalk> shortTalk = null!;
    private Hook<SchedulerTalk> scheduler = null!;
    private Hook<SchedulerCommand> command = null!;
    private Hook<OpenTalk> talk = null!;
    private Hook<RaptureAtkModule.Delegates.OpenAddon> addon = null!;
    private ReceiveDialogue receive = null!;
    internal volatile bool Active;
    internal void Initialize(RoutineNativeSupport memory, IGameInteropProvider interop)
    {
        receive = Marshal.GetDelegateForFunctionPointer<ReceiveDialogue>(memory.Function(RoutineSignatures.TalkReceiveDialogueEvent));
        dialogue = RoutineNativeSupport.Hook<HandleDialogue>(lifetime,interop,memory.Function(RoutineSignatures.TalkHandleDialogue),Dialogue);
        shortTalk = RoutineNativeSupport.Hook<ShortTalk>(lifetime,interop,memory.Function(RoutineSignatures.TalkShortTalk),Short);
        scheduler = RoutineNativeSupport.Hook<SchedulerTalk>(lifetime,interop,memory.Function(RoutineSignatures.TalkSchedulerTalk),Schedule);
        command = RoutineNativeSupport.Hook<SchedulerCommand>(lifetime,interop,memory.Function(RoutineSignatures.TalkSchedulerCommand),Command);
        talk = RoutineNativeSupport.Hook<OpenTalk>(lifetime,interop,memory.Function(RoutineSignatures.TalkOpenTalk),Talk);
        addon = RoutineNativeSupport.Hook<RaptureAtkModule.Delegates.OpenAddon>(lifetime,interop,(nint)RaptureAtkModule.MemberFunctionPointers.OpenAddon,Addon);
        lifetime.Enable();
    }
    private void Dialogue(DialogueCallback* callback, int count, byte** text)
    {
        if (!Active || callback == null) { dialogue.Original(callback,count,text); return; }
        if (callback->Remaining <= 0) callback->SelectedEventImpl = (nint)(&callback->EventImpl0);
        else { callback->SelectedEventImpl = (nint)(&callback->EventImpl1); callback->Remaining--; }
        callback->Finished = 1;
        var result = default(AtkValue);
        receive((AtkModuleInterface.AtkEventInterface*)callback,&result,null,0);
    }
    private void Short(EventSceneModule* self, nint target, nint text, nint name, float duration, int a, int b, byte voice)
    { if (!Active) shortTalk.Original(self,target,text,name,duration,a,b,voice); }
    private void Schedule(SchedulerControl* control, nint line, nint text, nint target, nint result)
    {
        if (!Active || control == null || result == 0) { scheduler.Original(control,line,text,target,result); return; }
        Finish(control);
        ((byte*)result)[4] = 0;
    }
    private void Command(AtkModuleInterface.AtkEventInterface* self, int value, AtkValue* values, uint count, uint unknown)
    {
        if (!Active || value != 0 || self == null) { command.Original(self,value,values,count,unknown); return; }
        Finish((SchedulerControl*)self);
    }
    private ushort Talk(AgentCutscene* self, uint count, AtkValue* values, AtkModuleInterface.AtkEventInterface* events, ulong kind)
        => Active ? (ushort)0 : talk.Original(self,count,values,events,kind);
    private ushort Addon(RaptureAtkModule* self, uint id, uint count, AtkValue* values,
        AtkModuleInterface.AtkEventInterface* events, ulong kind, ushort parent, int layer)
    {
        if (Active && self != null)
        {
            var names = self->AddonNames.AsSpan();
            if (id < names.Length)
            {
                var name = names[(int)id].AsSpan();
                if (name.SequenceEqual("Talk"u8) || name.SequenceEqual("TalkSubtitle"u8)) return 0;
            }
        }
        return addon.Original(self,id,count,values,events,kind,parent,layer);
    }
    private static void Finish(SchedulerControl* control)
    {
        control->Flags = (ushort)((control->Flags & 0xfff9) | 4);
        nint callback = control->TextFinishedCallback, context = control->TextFinishedContext;
        if (callback != 0) ((delegate* unmanaged<nint,void>)callback)(context);
    }
    public void Dispose() { Active = false; lifetime.Dispose(); }

    [StructLayout(LayoutKind.Explicit,Size=0x80)]
    private struct DialogueCallback
    {
        [FieldOffset(0x50)] public int Remaining;
        [FieldOffset(0x67)] public byte Finished;
        [FieldOffset(0x68)] public nint EventImpl0;
        [FieldOffset(0x70)] public nint EventImpl1;
        [FieldOffset(0x78)] public nint SelectedEventImpl;
    }
    [StructLayout(LayoutKind.Explicit,Size=0x80)]
    private struct SchedulerControl
    {
        [FieldOffset(0x40)] public ushort Flags;
        [FieldOffset(0x70)] public nint TextFinishedCallback;
        [FieldOffset(0x78)] public nint TextFinishedContext;
    }
}
