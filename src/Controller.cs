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
    uint last;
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
        last=Connected ? Buttons() : 0;
    }
    static void Pump(){ SDL_PumpEvents(); SDL_FlushEvents(0,65535); }
    uint Buttons()
    {
        uint mask=0;
        for(int i=0;i<Labels.Length;i++)
            if(i<21 ? SDL_GameControllerGetButton(handle,i)!=0 : SDL_GameControllerGetAxis(handle,i-17)>16000) mask|=1u<<i;
        return mask;
    }
    public int Read()
    {
        Pump();
        if(!Connected) return -2;
        uint current=Buttons(), edges=current & ~last;
        last=current;
        return edges==0 ? -1 : System.Numerics.BitOperations.TrailingZeroCount(edges);
    }
    void Close(){ if(handle!=0) SDL_GameControllerClose(handle); handle=0; }
    public void Dispose(){ Close(); if(ready) SDL_Quit(); }
}
