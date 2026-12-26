using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Cycler;
public class Client
{
    public required int Pid {get;init;}
    public required string Title {get;init;}
    public bool Included {get;set;}
}
public partial class MainWindow : Window
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd,int id);
    int lastPid;
    FocusSwitch.History history=new();
    Dictionary<int,nint> windows=new();
    long refreshAt;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd,int attr,ref int value,int size);

    static readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"POLCycler","settings.json");
    Preferences pref=new();
    readonly Controller pad=new();
    readonly DispatcherTimer timer=new(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(8)};
    readonly Travel travel=new();
    bool switching, pendingController;
    int pending;
    long generation;
    readonly Forms.NotifyIcon icon=new(){Text="POLCycler"};
    readonly List<(string label,uint mods,uint vk)> keys=new();
    List<Client> clients=new();
    nint hwnd;
    bool running, scanning;
    int binding;
    long lastSwitch, deadline, switchId;
    public MainWindow()
    {
        InitializeComponent();
        scrollTimer.Tick+=ScrollDrag;
        Deactivated+=(_,_)=>EndDrag();
        try{
            if(File.Exists(path)) pref=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path))??new();
            if(pref.Order==null || (uint)pref.Next>=Controller.Labels.Length || (uint)pref.Prev>=Controller.Labels.Length) pref=new();
        }catch(Exception){pref=new();}
        if((uint)pref.Jump>=Controller.Labels.Length || pref.Jump==pref.Next || pref.Jump==pref.Prev) pref.Jump=-1;
        Repeat.IsChecked=pref.Repeat;
        Order.Text=pref.Order;
        Tray.IsChecked=pref.Tray;
        Assist.IsChecked=pref.FocusAssist;
        KeyboardOn.IsChecked=pref.Keys;
        PadOn.IsChecked=pref.Pad;
        foreach(var (label,mods) in new[]{("Ctrl + Alt",3u),("Ctrl + Shift",6u),("Alt + Shift",5u),("Ctrl",2u),("Alt",1u),("Shift",4u)})
        {
            for(uint i=1;i<=12;i++) keys.Add(($"{label} + F{i}",mods,111+i));
            keys.Add((label+" + `",mods,192));
        }
        NextKey.ItemsSource=keys.Select(k=>k.label).ToArray();
        PrevKey.ItemsSource=keys.Select(k=>k.label).ToArray();
        NextKey.SelectedIndex=Math.Clamp(pref.Forward,0,keys.Count-1);
        PrevKey.SelectedIndex=Math.Clamp(pref.Back,0,keys.Count-1);
        NextKey.SelectionChanged+=Options;
        PrevKey.SelectionChanged+=Options;
        timer.Tick+=Poll;
        icon.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        icon.DoubleClick+=(_,_)=>Restore();
        icon.ContextMenuStrip=new Forms.ContextMenuStrip();
        icon.ContextMenuStrip.Items.Add("Open",null,(_,_)=>Restore());
        icon.ContextMenuStrip.Items.Add("Exit",null,(_,_)=>Close());
        StateChanged+=(_,_)=>{
            if(WindowState==WindowState.Minimized && pref.Tray){icon.Visible=true;Hide();}
        };
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd)?.AddHook(Hook);
            int dark=1;
            DwmSetWindowAttribute(hwnd,20,ref dark,4);
        };
        Loaded+=(_,e)=>{Refresh(this,e); Scan(this,e); Labels();};
        Closed+=(_,_)=>{Halt(); icon.Visible=false; icon.ContextMenuStrip?.Dispose(); icon.Dispose(); pad.Dispose();};
    }
    // Only the list grows. Keep the outer scrollbar available on short displays.
    void FitList(object sender, ScrollChangedEventArgs e)
    {
        if(e.OriginalSource!=Body || Rows.ActualHeight<=0 || Body.ViewportHeight<=0) return;
        double controls=Contents.ActualHeight-Rows.ActualHeight;
        double height=Math.Max(Rows.MinHeight,Math.Floor(Body.ViewportHeight-controls));
        if(Math.Abs(Rows.Height-height)>=1) Rows.Height=height;
    }
    void Restore(){Show(); WindowState=WindowState.Normal; Activate(); icon.Visible=false;}
    void ExitApp(object s,RoutedEventArgs e)=>Close();
    void Save()
    {
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path+".tmp",JsonSerializer.Serialize(pref));
            File.Move(path+".tmp",path,true);
        }catch(Exception ex){Status.Text="Settings could not be saved. "+ex.Message;}
    }
    void Options(object s,RoutedEventArgs e)
    {
        if(s!=Tray && s!=Assist && s!=Repeat) Halt();
        pref.Repeat=Repeat.IsChecked==true;
        if(!pref.Repeat) travel.Reset();
        pref.FocusAssist=Assist.IsChecked==true;
        pref.Tray=Tray.IsChecked==true;
        pref.Keys=KeyboardOn.IsChecked==true;
        pref.Pad=PadOn.IsChecked==true;
        pref.Forward=NextKey.SelectedIndex;
        pref.Back=PrevKey.SelectedIndex;
        Save();
    }
    void Refresh(object s,RoutedEventArgs e)
    {
        Halt();
        var old=clients.ToDictionary(c=>c.Pid,c=>c.Included);
        clients.Clear();
        foreach(var p in Process.GetProcessesByName("pol"))
        using(p)
        {
            try{
                var h=p.MainWindowHandle;
                if(h==0) continue;
                var title=p.MainWindowTitle.Trim();
                clients.Add(new(){Pid=p.Id,Title=title.Length==0?"(untitled)":title,Included=old.GetValueOrDefault(p.Id,true)});
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        SortRows();
        Status.Text=clients.Count==0?"No pol.exe windows found. Refresh after logging in.":"Stopped · Select characters and press Start.";
    }
    void SortRows()
    {
        clients=clients.OrderBy(c=>pref.Rank(pref.Match(c.Title))).ThenBy(c=>c.Title,Preferences.Compare).ThenBy(c=>c.Pid).ToList();
        Rows.ItemsSource=clients;
        UpdateCount();
    }
    void UpdateCount()=>Count.Text=$"{clients.Count(c=>c.Included)} of {clients.Count} selected";
    void CheckedRow(object s,RoutedEventArgs e)
    {
        Rows.SelectedItem=((CheckBox)s).DataContext;
        UpdateCount();
        if(running && clients.Count(c=>c.Included)<2) Halt();
    }
    void All(object s,RoutedEventArgs e)=>SelectAll(true);
    void Clear(object s,RoutedEventArgs e)=>SelectAll(false);
    void SelectAll(bool value)
    {
        if(!value) Halt();
        foreach(var c in clients) c.Included=value;
        Rows.Items.Refresh(); UpdateCount();
    }
    void Apply(object s,RoutedEventArgs e)
    {
        pref.Order=Order.Text;
        Order.Text=pref.Order=string.Join(", ",pref.Names());
        SortRows(); Status.Text=running?"Running · Order updated.":"Stopped · Order updated."; Save();
    }
    void Up(object s,RoutedEventArgs e)=>MoveRow(-1);
    void Down(object s,RoutedEventArgs e)=>MoveRow(1);
    void MoveRow(int step)
    {
        int i=Rows.SelectedIndex;
        MoveTo(i,i+step);
    }
    void MoveTo(int i,int j)
    {
        if(i<0 || i>=clients.Count || j<0 || j>=clients.Count || i==j) return;
        if(Order.Text!=pref.Order){Status.Text="Save your edited order before moving rows.";return;}
        var selected=clients[i];
        Roster.Move(clients,i,j);
        pref.Reorder(clients.Select(c=>pref.Match(c.Title)));
        Order.Text=pref.Order;
        Rows.Items.Refresh(); Rows.SelectedItem=selected; Rows.ScrollIntoView(selected); Save();
    }
    void Labels()
    {
        JumpLabel.Text="Jump 3 · "+(pref.Jump<0?"Unbound":Controller.Labels[pref.Jump]);
        NextLabel.Text="Forward · "+Controller.Labels[pref.Next];
        PrevLabel.Text="Back · "+Controller.Labels[pref.Prev];
    }
    void Scan(object s,RoutedEventArgs e)
    {
        Halt(); scanning=true;
        try{
            var list=pad.Scan();
            Device.ItemsSource=list;
            Device.SelectedItem=list.FirstOrDefault(x=>x.ToString()==pref.Device)??list.FirstOrDefault();
            pad.Open(Device.SelectedItem as Controller.Entry);
            if(!pad.Connected && pref.Pad) Status.Text="No controller available. Connect one and refresh, or enable hotkeys.";
        }catch(Exception ex){Status.Text="Controller unavailable. "+ex.Message;}
        finally{scanning=false;}
    }
    void DeviceChanged(object s,SelectionChangedEventArgs e)
    {
        if(scanning) return;
        Halt(); pad.Open(Device.SelectedItem as Controller.Entry);
        pref.Device=Device.SelectedItem?.ToString()??""; Save();
    }
    void BindJump(object s,RoutedEventArgs e)=>Bind(3);
    void ClearJump(object s,RoutedEventArgs e){if(binding!=0) Halt();pref.Jump=-1; Labels(); Save();}
    void BindNext(object s,RoutedEventArgs e)=>Bind(1);
    void BindPrev(object s,RoutedEventArgs e)=>Bind(-1);
    void Bind(int direction)
    {
        Halt();
        if(!pad.Connected){Status.Text="Connect a controller and refresh first.";return;}
        pad.Prime(); binding=direction; deadline=Environment.TickCount64+10000;
        Status.Text="Press a controller button within 10 seconds."; timer.Start();
    }
    void Poll(object? s,EventArgs e)
    {
        int button=pad.Read();
        if(button==-2){
            timer.Stop(); binding=0; travel.Reset(); pending=0;
            if(!pref.Keys) Halt();
            Status.Text=running?"Running · Keyboard only. Controller disconnected.":"Controller disconnected. Refresh to reconnect.";return;
        }
        if(binding!=0){
            if(Environment.TickCount64>deadline){Halt();return;}
            if(button<0) return;
            if((binding!=1 && button==pref.Next) || (binding!=-1 && button==pref.Prev) || (binding!=3 && button==pref.Jump)){Status.Text="Already assigned. Press another button.";return;}
            if(binding==1) pref.Next=button; else if(binding==-1) pref.Prev=button; else pref.Jump=button;
            Halt(); Labels(); Save(); return;
        }
        if(!running) return;
        bool jump=button>=0 && pref.Jump>=0 && pad.Frame.Presses.Contains(pref.Jump);
        bool allowed=!jump || clients.Count(c=>c.Included)>=4;
        int steps=travel.Read(pad.Frame,pref,Environment.TickCount64,!switching,allowed);
        if(steps!=0) Cycle(steps,true);
        else if(!allowed) Status.Text="Running · Jump 3 needs at least four selected characters.";
    }
    void Halt()
    {
        generation++; switching=false; pending=0; travel.Reset();
        switchId++; running=false; binding=0; timer.Stop();
        if(hwnd!=0){UnregisterHotKey(hwnd,1); UnregisterHotKey(hwnd,2);}
        StartButton.IsEnabled=true; StopButton.IsEnabled=false; Status.Text="Stopped";
    }
    void Stop(object s,RoutedEventArgs e)=>Halt();
    bool Register(int id,int index)
    {
        var key=keys[index];
        return RegisterHotKey(hwnd,id,key.mods|0x4000,key.vk);
    }
    void Start(object s,RoutedEventArgs e)
    {
        Halt();
        if(clients.Count(c=>c.Included) is <2 or >8){Status.Text="Select 2 to 8 characters.";return;}
        if(!pref.Keys && !(pref.Pad && pad.Connected)){Status.Text="Enable hotkeys or connect and enable a controller.";return;}
        var level=WindowFinder.Elevated(Environment.ProcessId);
        if(level.HasValue && clients.Any(c=>c.Included && WindowFinder.Elevated(c.Pid) is bool other && other!=level.Value))
            MessageBox.Show(this,"POLCycler and a selected game are running with different permissions. This can block switching. Run both at the same privilege level.","Focus warning",MessageBoxButton.OK,MessageBoxImage.Warning);
        lastPid=0; history=new(); refreshAt=0;
        if(pref.Keys && (!Register(1,pref.Forward)||!Register(2,pref.Back))){
            Halt(); Status.Text="Hotkey unavailable. Choose two different, unused shortcuts.";return;
        }
        if(pref.Pad && pad.Connected){pad.Prime();timer.Start();}
        running=true; StartButton.IsEnabled=false; StopButton.IsEnabled=true;
        Status.Text=timer.IsEnabled?(pref.Keys?"Running · Keyboard and controller":"Running · Controller"):"Running · Keyboard";
    }
    nint Hook(nint window,int msg,nint w,nint l,ref bool handled)
    {
        if(msg==0x312 && (w==1 || w==2)){handled=true;Cycle(w==1?1:-1);}
        return 0;
    }
    async void Cycle(int step,bool controller=false)
    {
        if(!running) return;
        if(switching){
            pending+=step;
            pendingController=controller;
            return;
        }
        long session=generation;
        switching=true;
        try{
            while(session==generation && running && step!=0){
                pending=0;
                await SwitchOnce(step,controller);
                if(session!=generation) return;
                step=pending;
                controller=pendingController;
            }
        }finally{
            if(session==generation){switching=false;pending=0;}
        }
    }
    async System.Threading.Tasks.Task SwitchOnce(int step,bool controller)
    {
        lastSwitch=Environment.TickCount64;
        long started=Stopwatch.GetTimestamp();
        // Reuse only verified handles during a burst. Rescan after two seconds,
        // a selection change with a new PID, or a replaced/hidden window.
        if(lastSwitch>=refreshAt || clients.Any(c=>c.Included &&
            (!windows.TryGetValue(c.Pid,out var handle) || !WindowFinder.Reusable(handle,c.Pid))))
        {
            windows=WindowFinder.Find(clients.Where(c=>c.Included).Select(c=>c.Pid).ToHashSet());
            refreshAt=lastSwitch+2000;
        }
        var live=clients.Where(c=>c.Included && windows.ContainsKey(c.Pid)).ToList();
        if(live.Count<2){Halt(); Status.Text="Fewer than two windows remain. Refresh and start again.";return;}
        var origin=WindowFinder.GetForegroundWindow();
        int i=live.FindIndex(c=>windows[c.Pid]==origin);
        bool betweenGames=i>=0;
        bool fast=history.PreferLinked(betweenGames);
        if(i<0) i=live.FindIndex(c=>c.Pid==lastPid);
        else lastPid=live[i].Pid;
        var target=live[FocusSwitch.Next(live.Count,i,step)];
        var h=windows[target.Pid];
        if(h==origin) return;
        if(!WindowFinder.Ready(h)){pending=0; travel.Reset(); Status.Text="Running · "+target.Title+" is unresponsive.";return;}
        long id=++switchId;
        bool Valid()=>running && id==switchId && target.Included &&
            Environment.TickCount64-lastSwitch<500 && WindowFinder.Owns(h,target.Pid);
        var result=await FocusSwitch.Run(origin,h,WindowFinder.GetForegroundWindow,Valid,
            stage=>WindowFinder.Request(h,origin,stage),
            controller && pref.FocusAssist ? FocusSwitch.TapAlt : null,System.Threading.Tasks.Task.Delay,fast);
        if(!Valid() || result==FocusSwitch.Stage.Cancelled){
            if(id==switchId){pending=0; travel.Reset();}
            return;
        }
        history.Observe(result,betweenGames);
        if(result==FocusSwitch.Stage.Blocked){
            pending=0; travel.Reset(); refreshAt=0;
            Status.Text="Running · Focus blocked. Close menus and check app permissions.";
            return;
        }
        lastPid=target.Pid;
        Status.Text=$"Running · {target.Title} · {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms"+(result switch
        {
            FocusSwitch.Stage.Linked=>fast ? " (linked)" : " (input retry)",
            FocusSwitch.Stage.Alt=>" (Alt retry)",
            FocusSwitch.Stage.ZOrder=>" (window order retry)",
            _=>""
        });
    }
}
