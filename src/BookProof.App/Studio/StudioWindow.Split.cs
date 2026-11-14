using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Grid LinkedSplitLayout(SourceBuffer[] buffers,Control code,Control preview)
    {
        var side=buffers[0].Side;var book=Session.BookFor(side)!;
        var path=State.ResourceFor(side,book)??buffers[0].Path;var view=State.ViewFor(side,path);
        var ratio=double.IsFinite(view.SplitRatio)?Math.Clamp(view.SplitRatio,.15,.85):.5;
        var grid=new Grid {ColumnDefinitions=new(),Tag=new DocumentLocation(side,path),Classes={"studio-linked-split"}};
        var source=new ColumnDefinition(new GridLength(ratio,GridUnitType.Star)){MinWidth=96};
        var design=new ColumnDefinition(new GridLength(1-ratio,GridUnitType.Star)){MinWidth=96};
        grid.ColumnDefinitions.Add(source);grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(5)));grid.ColumnDefinitions.Add(design);
        grid.SizeChanged+=(_,_)=>{source.MinWidth=design.MinWidth=Math.Max(96,(grid.Bounds.Width-5)*.15);};
        var divider=new GridSplitter {ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext,Focusable=true,KeyboardIncrement=16,DragIncrement=1,Classes={"studio-linked-divider"}};
        AutomationProperties.SetName(divider,"Resize Code and Design panes");
        const string help="Drag or use Left/Right arrow keys to resize. Home or double-click balances the panes.";
        AutomationProperties.SetHelpText(divider,help);ToolTip.SetTip(divider,help);
        void Remember(object? sender,AvaloniaPropertyChangedEventArgs args)
        {
            if(args.Property!=ColumnDefinition.WidthProperty)return;
            var total=source.Width.Value+design.Width.Value;
            if(source.Width.IsStar&&design.Width.IsStar&&total>0)view.SplitRatio=Math.Clamp(source.Width.Value/total,.15,.85);
        }
        void Balance(){source.Width=new(.5,GridUnitType.Star);design.Width=new(.5,GridUnitType.Star);view.SplitRatio=.5;}
        source.PropertyChanged+=Remember;design.PropertyChanged+=Remember;
        RegisterViewCleanup(()=>{source.PropertyChanged-=Remember;design.PropertyChanged-=Remember;});
        divider.DoubleTapped+=(_,e)=>{Balance();e.Handled=true;};
        divider.KeyDown+=(_,e)=>{if(e.Key==Key.Home){Balance();e.Handled=true;}};
        Place(grid,SourcePane("HTML SOURCE",path,code),0,0);Place(grid,divider,0,1);
        Place(grid,SourcePane("DESIGN",buffers.All(b=>b.ReadOnly)?"Read-only original":"Editable · shared draft",preview),0,2);
        return grid;
    }
}
