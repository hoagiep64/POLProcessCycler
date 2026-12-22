using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cycler;

// Adapted from the supplied 2.0.0 WindowFinder. Collect all requested PIDs
// in a single pass and never wait or yield while input queues are joined.
internal static class WindowFinder
{
    delegate bool Visitor(nint h,nint state);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visit,nint state);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] static extern nint GetWindow(nint h,uint cmd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern nint Style(nint h,int index);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(nint h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool ShowWindow(nint h,int cmd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(nint h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool attach);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(nint h);

    internal static Dictionary<int,nint> Find(HashSet<int> ids)
    {
        var found=new Dictionary<int,nint>();
        var titled=new HashSet<int>();
        EnumWindows((h,state)=>{
            GetWindowThreadProcessId(h,out int pid);
            if(!ids.Contains(pid) || titled.Contains(pid) || !IsWindowVisible(h) ||
               GetWindow(h,4)!=0 || (Style(h,-20)&0x80)!=0) return true;
            if(GetWindowTextLengthW(h)>0){found[pid]=h; titled.Add(pid);}
            else found.TryAdd(pid,h);
            return titled.Count<ids.Count;
        },0);
        return found;
    }
    internal static bool Owns(nint h,int pid)=>GetWindowThreadProcessId(h,out int owner)!=0 && owner==pid;
    internal static bool Ready(nint h)=>!IsHungAppWindow(h);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    internal static bool Reusable(nint h,int pid)=>Owns(h,pid) && IsWindowVisible(h) && GetWindow(h,4)==0;
    static bool Raise(nint h)
    {
        if(GetForegroundWindow()==h) return true;
        BringWindowToTop(h);
        return GetForegroundWindow()==h || SetForegroundWindow(h);
    }
    internal static bool Request(nint h,nint original,FocusSwitch.Stage stage)
    {
        if(stage==FocusSwitch.Stage.Direct || IsIconic(h)) ShowWindow(h,9);
        if(stage==FocusSwitch.Stage.Linked)
        {
            if(!Ready(original) || !Ready(h)) return false;
            uint fg=GetWindowThreadProcessId(original,out _),target=GetWindowThreadProcessId(h,out _),self=GetCurrentThreadId();
            bool a=false,b=false;
            try{
                a=fg!=0 && fg!=self && AttachThreadInput(fg,self,true);
                b=target!=0 && target!=self && target!=fg && AttachThreadInput(target,self,true);
                return Raise(h);
            }finally{
                if(b) AttachThreadInput(target,self,false);
                if(a) AttachThreadInput(fg,self,false);
            }
        }
        if(stage==FocusSwitch.Stage.ZOrder && (Style(h,-20)&8)==0)
        {
            const uint flags=1|2|0x10|0x40;
            if(SetWindowPos(h,-1,0,0,0,0,flags))
            {
                if(!SetWindowPos(h,-2,0,0,0,0,flags))
                    SetWindowPos(h,-2,0,0,0,0,flags);
            }
        }
        return Raise(h);
    }

    [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(SafeAccessTokenHandle token,int kind,out int value,int size,out int length);
    internal static bool? Elevated(int pid)
    {
        using var process=OpenProcess(0x1000,false,pid);
        if(process.IsInvalid || !OpenProcessToken(process,8,out var token)) return null;
        using(token) return GetTokenInformation(token,20,out int value,4,out _) ? value!=0 : null;
    }
}
