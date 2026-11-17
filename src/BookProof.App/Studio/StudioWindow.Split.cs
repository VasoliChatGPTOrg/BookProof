using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Grid LinkedSplitLayout( SourceBuffer[] buffers, Control code, Control preview )
    {
        var side = buffers[ 0 ].Side;
        var book = Session.BookFor( side )!;
        var path = State.ResourceFor( side, book ) ?? buffers[ 0 ].Path;
        var view = State.ViewFor( side, path );
        var ratio = double.IsFinite( view.SplitRatio ) ? Math.Clamp( view.SplitRatio, .15, .85 ):.5;
        var stacked = State.StackedSplits.GetValueOrDefault( side );
        var grid = new Grid
        {
            Tag = new DocumentLocation( side, path ),
            Classes =
            {
                "studio-linked-split"
            }
        };
        AvaloniaObject source, design;
        if ( stacked )
        {
            var first = new RowDefinition( new GridLength( ratio, GridUnitType.Star ) )
            {
                MinHeight = 72
            };
            var last = new RowDefinition( new GridLength( 1 - ratio, GridUnitType.Star ) )
            {
                MinHeight = 72
            };
            grid.RowDefinitions.Add( first );
            grid.RowDefinitions.Add( new RowDefinition( new GridLength( 5 ) ) );
            grid.RowDefinitions.Add( last );
            source = first;
            design = last;
            grid.SizeChanged += ( _, _ ) => first.MinHeight = last.MinHeight = Math.Max( 72, ( grid.Bounds.Height - 5 ) * .15 );
        }
        else
        {
            var first = new ColumnDefinition( new GridLength( ratio, GridUnitType.Star ) )
            {
                MinWidth = 96
            };
            var last = new ColumnDefinition( new GridLength( 1 - ratio, GridUnitType.Star ) )
            {
                MinWidth = 96
            };
            grid.ColumnDefinitions.Add( first );
            grid.ColumnDefinitions.Add( new ColumnDefinition( new GridLength( 5 ) ) );
            grid.ColumnDefinitions.Add( last );
            source = first;
            design = last;
            grid.SizeChanged += ( _, _ ) => first.MinWidth = last.MinWidth = Math.Max( 96, ( grid.Bounds.Width - 5 ) * .15 );
        }
        GridLength Length( AvaloniaObject definition ) => stacked ? ( ( RowDefinition ) definition ).Height:( ( ColumnDefinition ) definition ).Width;
        void SetLength( AvaloniaObject definition, double value )
        {
            if ( stacked )
            {
                ( ( RowDefinition ) definition ).Height = new( value, GridUnitType.Star );
            }
            else
            {
                ( ( ColumnDefinition ) definition ).Width = new( value, GridUnitType.Star );
            }
        }
        var divider = new GridSplitter
        {
            ResizeDirection = stacked ? GridResizeDirection.Rows:GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Focusable = true,
            KeyboardIncrement = 16,
            DragIncrement = 1,
            Classes =
            {
                "studio-linked-divider"
            }
        };
        AutomationProperties.SetName( divider, "Resize Code and Design panes" );
        var help = stacked ? "Drag or use Up/Down arrow keys to resize. Home or double-click balances the panes.":"Drag or use Left/Right arrow keys to resize. Home or double-click balances the panes.";
        Explain( divider, help );
        void Remember( object? sender, AvaloniaPropertyChangedEventArgs args )
        {
            if ( args.Property != ( stacked ? RowDefinition.HeightProperty:ColumnDefinition.WidthProperty ) )
                return;
            var first = Length( source );
            var last = Length( design );
            var total = first.Value + last.Value;
            if ( first.IsStar && last.IsStar && total > 0 )
            {
                view.SplitRatio = Math.Clamp( first.Value / total, .15, .85 );
            }
        }
        void Balance()
        {
            SetLength( source, .5 );
            SetLength( design, .5 );
            view.SplitRatio = .5;
        }
        source.PropertyChanged += Remember;
        design.PropertyChanged += Remember;
        Views.Register( () =>
        {
            source.PropertyChanged -= Remember;
            design.PropertyChanged -= Remember;
        } );
        divider.DoubleTapped += ( _, e ) =>
        {
            Balance();
            e.Handled = true;
        };
        divider.KeyDown += ( _, e ) =>
        {
            if ( e.Key == Key.Home )
            {
                Balance();
                e.Handled = true;
            }
        };
        Place( grid, SourcePane( "HTML SOURCE", path, code ), 0, 0 );
        Place( grid, divider, stacked ? 1:0, stacked ? 0:1 );
        Place( grid, SourcePane( "DESIGN", buffers.All( b => b.ReadOnly ) ? "Read-only original":"Editable · shared draft", preview ), stacked ? 2:0, stacked ? 0:2 );
        return grid;
    }
}
