using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Cycler;

public class Preferences
{
    public string Order {get;set;} = "";
    public bool Tray {get;set;}
    public bool FocusAssist {get;set;} = true;
    public bool Keys {get;set;}
    public bool Pad {get;set;} = true;
    public int Next {get;set;} = 4;
    public int Prev {get;set;} = 5;
    public int Jump {get;set;} = -1;
    public bool Repeat {get;set;}
    public int Forward {get;set;}
    public int Back {get;set;} = 1;
    public string Device {get;set;} = "";
    public static readonly StringComparer Compare = StringComparer.OrdinalIgnoreCase;
    public List<string> Names() => Order.Split(',',StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(Compare).ToList();
    public string Match(string title)
    {
        var names=Names();
        return names.FirstOrDefault(n=>Compare.Equals(n,title))
            ?? names.FirstOrDefault(n=>Regex.IsMatch(title,@"(?<![a-zA-Z])"+Regex.Escape(n)+@"(?![a-zA-Z])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            ?? title;
    }
    public int Rank(string name)
    {
        int i=Names().FindIndex(n=>Compare.Equals(n,name));
        return i<0 ? int.MaxValue : i;
    }
    public void Reorder(IEnumerable<string> visible)
    {
        var live=visible.Distinct(Compare).ToList();
        var all=Names().Union(live,Compare).ToList();
        int j=0;
        for(int i=0;i<all.Count;i++)
            if(live.Contains(all[i],Compare)) all[i]=live[j++];
        Order=string.Join(", ",all);
    }
}
