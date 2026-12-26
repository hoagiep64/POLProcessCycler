using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace Cycler;
internal sealed class Controller : IDisposable
{
    const string Lib="SDL2.dll";
    [DllImport(Lib)] static extern int SDL_SetHint(string key,string val);
    [DllImport(Lib)] static extern int SDL_Init(uint flags);
    [DllImport(Lib)] static extern void SDL_Quit();
    [DllImport(Lib)] static extern int SDL_NumJoysticks();
    [DllImport(Lib)] static extern int SDL_IsGameController(int i);
    [DllImport(Lib)] static extern nint SDL_GameControllerNameForIndex(int i);
    [DllImport(Lib)] static extern nint SDL_GameControllerOpen(int i);
    [DllImport(Lib)] static extern void SDL_GameControllerClose(nint pad);
    [DllImport(Lib)] static extern int SDL_GameControllerGetAttached(nint pad);
    [DllImport(Lib)] static extern byte SDL_GameControllerGetButton(nint pad,int id);
    [DllImport(Lib)] static extern short SDL_GameControllerGetAxis(nint pad,int id);
    [DllImport(Lib)] static extern void SDL_PumpEvents();
    [DllImport(Lib)] static extern void SDL_FlushEvents(uint min,uint max);
    public static readonly string[] Labels={"A / Cross","B / Circle","X / Square","Y / Triangle","Back / Share","Guide / PS","Start / Options","L3","R3","LB / L1","RB / R1","D-pad up","D-pad down","D-pad left","D-pad right","Misc","Paddle 1","Paddle 2","Paddle 3","Paddle 4","Touchpad","LT / L2","RT / R2"};
    public record Entry(int Index,string Name)
    {
        public override string ToString()=>$"{Index} · {Name}";
    }
    bool ready;
    nint handle;
    int instance;
    // SDL can delay Guide releases. Resolve the physical button from the
    // active mapping, so rapid PS presses remain separate on a DualSense.
    [StructLayout(LayoutKind.Explicit,Size=16)]
    struct ButtonBinding
    {
        [FieldOffset(0)] public int kind;
        [FieldOffset(4)] public int button;
    }
    [DllImport(Lib)] static extern ButtonBinding SDL_GameControllerGetBindForButton(nint pad,int button);
    [DllImport(Lib)] static extern byte SDL_JoystickGetButton(nint joystick,int button);
    nint joystick;
    int rawGuide=-1;
    public readonly ButtonFrame Frame=new();
    [StructLayout(LayoutKind.Explicit, Size=56)]
    struct SdlEvent
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public int which;
        [FieldOffset(12)] public byte control;
        [FieldOffset(16)] public short value;
    }
    readonly SdlEvent[] events=new SdlEvent[32];
    [DllImport(Lib)] static extern nint SDL_GameControllerGetJoystick(nint pad);
    [DllImport(Lib)] static extern int SDL_JoystickInstanceID(nint joystick);
    [DllImport(Lib)] static extern int SDL_PeepEvents([Out] SdlEvent[] buffer,int size,int action,uint low,uint high);
    public bool Connected => handle!=0 && SDL_GameControllerGetAttached(handle)!=0;
    public List<Entry> Scan()
    {
        Close();
        if(!ready){
            SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS","1");
            if(SDL_Init(0x2000)!=0) throw new InvalidOperationException("SDL initialization failed.");
            ready=true;
        }
        Pump();
        var items=new List<Entry>();
        for(int i=0;i<SDL_NumJoysticks();i++)
            if(SDL_IsGameController(i)!=0) items.Add(new(i,Marshal.PtrToStringUTF8(SDL_GameControllerNameForIndex(i))??"Controller"));
        return items;
    }
    public void Open(Entry? entry)
    {
        Close();
        if(entry!=null) handle=SDL_GameControllerOpen(entry.Index);
        joystick=Connected ? SDL_GameControllerGetJoystick(handle) : 0;
        instance=joystick!=0 ? SDL_JoystickInstanceID(joystick) : -1;
        var guide=Connected ? SDL_GameControllerGetBindForButton(handle,5) : default;
        rawGuide=guide.kind==1 ? guide.button : -1;
        Prime();
    }
    static void Pump(){ SDL_PumpEvents(); SDL_FlushEvents(0,65535); }
    uint Buttons()
    {
        uint mask=0;
        for(int i=0;i<Labels.Length;i++)
            if(i==5 && rawGuide>=0 ? SDL_JoystickGetButton(joystick,rawGuide)!=0 : i<21 ? SDL_GameControllerGetButton(handle,i)!=0 : SDL_GameControllerGetAxis(handle,i-17)>16000) mask|=1u<<i;
        return mask;
    }
    public void Prime()
    {
        Pump();
        Frame.Sync(Connected ? Buttons() : 0);
        Frame.Begin();
    }
    public int Read()
    {
        Frame.Begin();
        SDL_PumpEvents();
        if(!Connected) return -2;
        // SDL2 controller events. Drain this SDL instance in batches instead
        // of flushing quick presses before reading the final button state.
        int count;
        do {
            count=SDL_PeepEvents(events,events.Length,2,0,65535);
            for(int i=0;i<count;i++){
                var e=events[i];
                if(e.which!=instance) continue;
                if((e.type==0x603 || e.type==0x604) && e.control==rawGuide)
                    Frame.Set(5,e.type==0x603);
                else if((e.type==0x651 || e.type==0x652) && e.control<21 && !(e.control==5 && rawGuide>=0))
                    Frame.Set(e.control,e.type==0x651);
                else if(e.type==0x650 && (e.control==4 || e.control==5))
                    Frame.Set(e.control+17,e.value>16000);
            }
        }while(count==events.Length);
        Frame.Sync(Buttons());
        return Frame.Presses.Count==0 ? -1 : Frame.Presses[0];
    }
    void Close(){ if(handle!=0) SDL_GameControllerClose(handle); handle=0; }
    public void Dispose(){ Close(); if(ready) SDL_Quit(); }
}
