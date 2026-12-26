using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
namespace Cycler;

internal static class FocusSwitch
{
    internal enum Stage { Direct, Linked, Alt, ZOrder, Cancelled, Blocked }
    internal static int Next(int count,int index,int step) =>
        (((index<0 ? (step>0 ? -1 : 0) : index)+step%count)%count+count)%count;

    internal sealed class History
    {
        int linkedWins;
        public bool PreferLinked(bool betweenGames)=>betweenGames && linkedWins>=2;
        public void Observe(Stage result,bool betweenGames)
        {
            if(!betweenGames) return;
            linkedWins=result==Stage.Linked ? Math.Min(2,linkedWins+1) : 0;
        }
    }
    static readonly Stage[] normal=[Stage.Direct,Stage.Linked,Stage.Alt,Stage.ZOrder];
    static readonly Stage[] fast=[Stage.Linked,Stage.Direct,Stage.Alt,Stage.ZOrder];

    internal static async Task<Stage> Run(nint original,nint target,
        Func<nint> foreground,Func<bool> valid,Func<Stage,bool> request,
        Func<bool>? assist,Func<int,Task> wait,bool linkedFirst=false)
    {
        var previous=Stage.Cancelled;
        foreach(var stage in linkedFirst ? fast : normal)
        {
            if(!valid()) return Stage.Cancelled;
            var current=foreground();
            if(current==target) return previous;
            if(current!=original || (current==0 && stage!=Stage.Direct)) return Stage.Cancelled;
            if(stage==Stage.Alt)
            {
                if(assist==null || !assist()) continue;
                if(!valid() || foreground()!=original) return Stage.Cancelled;
            }
            previous=stage;
            bool accepted=request(stage);
            if(!valid()) return Stage.Cancelled;
            current=foreground();
            if(current==target) return stage;
            if(current!=original && current!=0) return Stage.Cancelled;
            // A rejected direct request can move straight to the input retry.
            // Give pending activations time before escalating to Alt or Z-order.
            if(!accepted && current!=0 && stage==Stage.Direct && !linkedFirst) continue;
            await wait(stage switch {Stage.ZOrder=>60, Stage.Alt=>24, _=>12});
            if(!valid()) return Stage.Cancelled;
            if(foreground()==target) return stage;
        }
        return Stage.Blocked;
    }

    // Win64 INPUT union starts at byte 8 and occupies 32 bytes.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    internal struct Input
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] events,int size);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal static bool TapAlt()
    {
        // Avoid modifying a shortcut, a drag, or a held key.
        for(int key=1;key<255;key++)
            if((key<0xC3 || key>0xDA) && (GetAsyncKeyState(key)&0x8000)!=0) return false;
        Input[] tap=[new(){type=1,key=0x12},new(){type=1,key=0x12,flags=2}];
        int size=Marshal.SizeOf<Input>();
        uint sent=SendInput(2,tap,size);
        if(sent==1) SendInput(1,[tap[1]],size);
        return sent==2;
    }
}
