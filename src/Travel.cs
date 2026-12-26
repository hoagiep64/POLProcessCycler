using System;
using System.Collections.Generic;
namespace Cycler;

// Retain complete taps between samples and reconcile with the final device
// state. A queued down and the matching state sample count as one press.
internal sealed class ButtonFrame
{
    public uint Down {get;private set;}
    public readonly List<int> Presses=new();
    public void Begin()=>Presses.Clear();
    public void Set(int key,bool held)
    {
        uint bit=1u<<key;
        if(held && (Down&bit)==0) Presses.Add(key);
        Down=held ? Down|bit : Down&~bit;
    }
    public void Sync(uint current)
    {
        uint edges=current & ~Down;
        while(edges!=0){
            Presses.Add(System.Numerics.BitOperations.TrailingZeroCount(edges));
            edges&=edges-1;
        }
        Down=current;
    }
}
internal sealed class Travel
{
    int held;
    long due;
    public void Reset(){held=0;due=0;}
    public int Read(ButtonFrame frame,Preferences p,long now,bool idle,bool allowJump=true)
    {
        int steps=0;
        bool pressed=false;
        foreach(int button in frame.Presses)
        {
            int direction=button==p.Next ? 1 : button==p.Prev ? -1 : allowJump && button==p.Jump ? 3 : 0;
            if(direction==0) continue;
            steps+=direction;
            pressed=true;
            held=Math.Abs(direction)==1 && p.Repeat ? direction : 0;
            due=now+300;
        }
        bool forward=(frame.Down&(1u<<p.Next))!=0,back=(frame.Down&(1u<<p.Prev))!=0;
        if(!p.Repeat || forward==back || held!=(forward?1:-1)) Reset();
        if(!pressed && idle && held!=0 && now>=due){
            due=now+135;
            return held;
        }
        return steps;
    }
}
