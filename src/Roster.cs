using System.Collections.Generic;

namespace Cycler;
internal static class Roster
{
    // The highlighted gap is measured before removing the dragged row.
    internal static int Destination(int index,int gap)=>gap>index ? gap-1 : gap;
    internal static void Move<T>(List<T> rows,int from,int to)
    {
        var item=rows[from];
        rows.RemoveAt(from);
        rows.Insert(to,item);
    }
}
