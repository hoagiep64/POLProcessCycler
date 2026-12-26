using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cycler;
public partial class MainWindow
{
    readonly DispatcherTimer scrollTimer=new(){Interval=TimeSpan.FromMilliseconds(90)};
    Client? picked;
    Point startPoint;
    bool dragging;
    ScrollViewer? listScroll;

    void PickRow(object sender,MouseButtonEventArgs e)
    {
        if(e.OriginalSource is not DependencyObject source) return;
        if(ItemsControl.ContainerFromElement(Rows,source) is not ListBoxItem row ||
            row.DataContext is not Client client) return;
        for(DependencyObject? node=source;node!=null && node!=row;node=VisualTreeHelper.GetParent(node))
            if(node is CheckBox) return;
        Rows.SelectedItem=client;
        row.Focus();
        startPoint=e.GetPosition(Rows);
        if(Rows.CaptureMouse()){
            picked=client;
            e.Handled=true;
        }
    }
    void DragRow(object sender,MouseEventArgs e)
    {
        if(picked==null) return;
        if(e.LeftButton!=MouseButtonState.Pressed){EndDrag();return;}
        var pt=e.GetPosition(Rows);
        if(!dragging){
            if(Math.Abs(pt.Y-startPoint.Y)<SystemParameters.MinimumVerticalDragDistance &&
               Math.Abs(pt.X-startPoint.X)<SystemParameters.MinimumHorizontalDragDistance) return;
            if(Order.Text!=pref.Order){
                Status.Text="Save your edited order before moving rows.";
                EndDrag();return;
            }
            dragging=true;
            for(DependencyObject? node=Rows.ItemContainerGenerator.ContainerFromItem(picked);
                node!=null && node!=Rows;node=VisualTreeHelper.GetParent(node))
                if(node is ScrollViewer scroll){listScroll=scroll;break;}
            scrollTimer.Start();
        }
        MarkGap(pt);
        e.Handled=true;
    }
    int MarkGap(Point pt)
    {
        DropLine.Visibility=Visibility.Collapsed;
        if(pt.X<0 || pt.X>=Rows.ActualWidth || pt.Y<0 || pt.Y>=Rows.ActualHeight){
            Rows.Cursor=Cursors.No;
            return -1;
        }
        Rows.Cursor=Cursors.SizeNS;
        int gap=-1;
        double y=0;
        for(int i=0;i<Rows.Items.Count;i++){
            if(Rows.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem row) continue;
            double top=row.TranslatePoint(new Point(),Rows).Y;
            if(pt.Y<top+row.ActualHeight/2){gap=i;y=top;break;}
            gap=i+1;y=top+row.ActualHeight;
        }
        if(gap>=0){
            DropLine.Margin=new Thickness(4,Math.Clamp(y-1,0,Rows.ActualHeight-2),4,0);
            DropLine.Visibility=Visibility.Visible;
        }
        return gap;
    }
    void ScrollDrag(object? sender,EventArgs e)
    {
        if(!dragging || listScroll==null) return;
        var pt=Mouse.GetPosition(Rows);
        if(pt.X<0 || pt.X>=Rows.ActualWidth || pt.Y<0 || pt.Y>=Rows.ActualHeight) return;
        if(pt.Y<16) listScroll.LineUp();
        else if(pt.Y>Rows.ActualHeight-16) listScroll.LineDown();
        else return;
        listScroll.UpdateLayout();
        MarkGap(pt);
    }
    void DropRow(object sender,MouseButtonEventArgs e)
    {
        if(picked==null) return;
        int index=clients.IndexOf(picked);
        int gap=dragging ? MarkGap(e.GetPosition(Rows)) : -1;
        EndDrag();
        e.Handled=true;
        if(index>=0 && gap>=0) MoveTo(index,Roster.Destination(index,gap));
    }
    void RowKey(object sender,KeyEventArgs e)
    {
        if(picked!=null && e.Key==Key.Escape){EndDrag();e.Handled=true;}
    }
    void RowCaptureLost(object sender,MouseEventArgs e)
    {
        if(picked!=null && !Rows.IsMouseCaptured) EndDrag();
    }
    void EndDrag()
    {
        if(picked==null) return;
        picked=null; dragging=false; listScroll=null;
        scrollTimer.Stop();
        DropLine.Visibility=Visibility.Collapsed;
        Rows.ClearValue(CursorProperty);
        if(Rows.IsMouseCaptured) Rows.ReleaseMouseCapture();
    }
}
