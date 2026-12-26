using System;
using System.Linq;
using System.Text.Json;
using Cycler;
void Check(bool ok,string label){if(!ok) throw new Exception(label);Console.WriteLine("PASS "+label);}
var p=new Preferences();
Check(!p.Tray,"taskbar default");
Check(p.Names().Count==0 && p.Rank("Alice")==int.MaxValue,"no preset names");
p.Order="Alice, Bob, Cara, Dan, Eve, Finn";
Check(p.Names().Count==6 && p.Rank("Alice")==0 && p.Rank("Finn")==5,"custom order");
Check(p.Rank(p.Match("FFXI - bOB"))==1 && p.Rank(p.Match("Bobx"))==int.MaxValue,"title matching");
p.Reorder(new[]{"Eve","Alice","Cara"});
Check(p.Order=="Eve, Bob, Alice, Dan, Cara, Finn","offline slots preserved");
p.Order=" Dan, eve, EVE , ,Cara";
Check(p.Names().Count==3,"normalization");
var sorted=new[]{"Zed","Abc","Eve","Dan"}.OrderBy(n=>p.Rank(p.Match(n))).ThenBy(n=>n,Preferences.Compare);
Check(string.Join(",",sorted)=="Dan,Eve,Abc,Zed","unlisted names");
p.Reorder(new[]{"Zed","Dan","eve","Abc"});
Check(p.Order=="Zed, Dan, Cara, eve, Abc","move new name");
p.Tray=true;
var saved=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(p))!;
Check(saved.Tray && saved.Order==p.Order,"round trip");
Check(JsonSerializer.Deserialize<Preferences>("{\"Tray\":true}")!.FocusAssist,"upgrade default");
Check(System.Runtime.InteropServices.Marshal.SizeOf<FocusSwitch.Input>()==40,"x64 input size");
Check(FocusSwitch.Next(6,2,1)==3 && FocusSwitch.Next(6,2,-1)==1,"resume from remembered position");
Check(FocusSwitch.Next(6,-1,-1)==5 && FocusSwitch.Next(6,-1,1)==0,"start both directions");
Check(FocusSwitch.Next(6,5,1)==0 && FocusSwitch.Next(6,0,-1)==5,"wrap");
async System.Threading.Tasks.Task Scenario(string label,FocusSwitch.Stage expected,string order,int taps,
    bool stop=false,bool change=false,bool held=false,bool enabled=true)
{
    int alt=0;
    nint current=1;
    bool valid=true;
    string log="";
    bool Tap(){alt++;return !held;}
    var result=await FocusSwitch.Run(1,2,()=>current,()=>valid,stage=>{
        log+=stage.ToString()[0];
        if(stage==expected) current=2;
        return true;
    },enabled?Tap:null,ms=>{
        if(change) current=3;
        if(stop) valid=false;
        return System.Threading.Tasks.Task.CompletedTask;
    });
    Check(result==expected && log==order && alt==taps,label);
}
await Scenario("normal",FocusSwitch.Stage.Direct,"D",0);
await Scenario("linked before Alt",FocusSwitch.Stage.Linked,"DL",0);
await Scenario("Alt recovery",FocusSwitch.Stage.Alt,"DLA",1);
await Scenario("last resort",FocusSwitch.Stage.ZOrder,"DLAZ",1);
await Scenario("all denied",FocusSwitch.Stage.Blocked,"DLAZ",1);
await Scenario("stop cancels",FocusSwitch.Stage.Cancelled,"D",0,stop:true);
await Scenario("changed foreground cancels",FocusSwitch.Stage.Cancelled,"D",0,change:true);
await Scenario("skip Alt when busy",FocusSwitch.Stage.ZOrder,"DLZ",1,held:true);
await Scenario("disabled or keyboard",FocusSwitch.Stage.ZOrder,"DLZ",0,enabled:false);
var history=new FocusSwitch.History();
history.Observe(FocusSwitch.Stage.Linked,true);
Check(!history.PreferLinked(true),"one linked win retains direct first");
history.Observe(FocusSwitch.Stage.Linked,true);
Check(history.PreferLinked(true) && !history.PreferLinked(false),"fast game path, normal browser path");
history.Observe(FocusSwitch.Stage.Direct,false);
Check(history.PreferLinked(true),"browser does not retrain game path");
history.Observe(FocusSwitch.Stage.Direct,true);
Check(!history.PreferLinked(true),"automatic reset after direct win");
async System.Threading.Tasks.Task Burst(bool fast,bool linked,string expected)
{
    nint fg=1;
    int waits=0;
    string log="";
    var result=await FocusSwitch.Run(1,2,()=>fg,()=>true,stage=>{
        log+=stage.ToString()[0];
        if(stage==(linked?FocusSwitch.Stage.Linked:FocusSwitch.Stage.Direct)) fg=2;
        return fg==2;
    },null,ms=>{waits+=ms;return System.Threading.Tasks.Task.CompletedTask;},fast);
    Check(result==(linked?FocusSwitch.Stage.Linked:FocusSwitch.Stage.Direct) &&
          log==expected && waits==(expected=="LD"?12:0),"request order and wait budget "+expected);
}
await Burst(false,false,"D");
await Burst(false,true,"DL");
await Burst(true,true,"L");
await Burst(true,false,"LD");

var buttons=new ButtonFrame();
var travel=new Travel();
var config=new Preferences(){Jump=10,Repeat=true};
void Down(int button)=>buttons.Set(button,true);
void Up(int button)=>buttons.Set(button,false);
int Read(long now,bool idle=true,bool allowJump=true){
    int steps=travel.Read(buttons,config,now,idle,allowJump);
    buttons.Begin();
    return steps;
}
for(int i=0;i<3;i++){Down(4);Up(4);}
Check(Read(0)==3,"three short taps in one sample");
Down(4);buttons.Sync(1u<<4);
Check(Read(5)==1 && Read(304)==0,"single press and hold delay");
Check(Read(305)==1 && Read(439)==0 && Read(440)==1,"hold repeat interval");
Check(Read(590,false)==0,"no automatic backlog while busy");
Up(4);Check(Read(591)==0 && Read(1000)==0,"release cancels repeat");
Down(5);Check(Read(1100)==-1 && Read(1400)==-1,"hold back");
travel.Reset();Check(Read(2000)==0,"reset discards hold");
Up(5);Down(10);Check(Read(2100)==3 && Read(2500)==0,"single jump per press");
Up(10);Down(10);Up(10);Check(Read(2600,true,false)==0,"small roster ignores jump");
Check(FocusSwitch.Next(6,4,3)==1 && FocusSwitch.Next(6,1,-3)==4,"jump wraps");
Check(FocusSwitch.Next(6,0,-13)==5 && FocusSwitch.Next(6,1,14)==3,"multiple laps");
Down(4);Up(4);Down(5);Up(5);Check(Read(2700)==0,"opposite taps cancel");
var oldSettings=JsonSerializer.Deserialize<Preferences>("{\"Next\":4,\"Prev\":5}")!;
Check(oldSettings.Jump==-1 && !oldSettings.Repeat,"upgrade retains single tap defaults");

int cases=0;
for(int count=2;count<=8;count++)
for(int from=0;from<count;from++)
for(int gap=0;gap<=count;gap++){
    var roster=Enumerable.Range(0,count).Select(n=>new {Name="Player"+n,Included=n%2==0}).ToList();
    var original=roster.ToArray();
    var moved=roster[from];
    var expected=original.Take(gap).Where(c=>c!=moved).Append(moved)
        .Concat(original.Skip(gap).Where(c=>c!=moved));
    Roster.Move(roster,from,Roster.Destination(from,gap));
    if(!roster.SequenceEqual(expected) || roster.Any(c=>!ReferenceEquals(c,original[Array.IndexOf(original,c)])))
        throw new Exception($"Roster mismatch {count}/{from}/{gap}");
    var prefs=new Preferences{Order=string.Join(", ",original.Select(c=>c.Name).Prepend("Absent").Append("Away"))};
    prefs.Reorder(roster.Select(c=>c.Name));
    if(!prefs.Names().SequenceEqual(roster.Select(c=>c.Name).Prepend("Absent").Append("Away")))
        throw new Exception("Saved order mismatch");
    cases++;
}
Check(cases==238,"drag gaps, row identity and saved order for all 238 placements");
var offline=new Preferences{Order="A, B, C, D, E, F"};
offline.Reorder(new[]{"F","A","C","E"});
Check(offline.Order=="F, B, A, D, C, E","offline characters retain interior slots after long drag");
