using Avalonia.Automation;
using Avalonia.Input;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Grid LinkedSplitLayout( SourceBuffer[] buffers, Control code, Control preview )
    {
        var side = buffers[ 0 ].Side;
        var book = Session.BookFor( side )!;
        var path = State.ResourceFor( side, book ) ?? buffers[ 0 ].Path;
        var view = State.ViewFor( side, path );
        var ratio = DocumentViewState.NormalizeSplit( view.SplitRatio );
        var stacked = State.StackedSplits.GetValueOrDefault( side );
        var dividerWidth = StudioLayout.Number( "Shell.Divider" );
        var minimumHeight = StudioLayout.Number( "SourcePane.MinimumStackedHeight" );
        var minimumWidth = StudioLayout.Number( "SourcePane.MinimumWidth" );
        var grid = new Grid
        {
            Tag = new DocumentLocation( side, path ),
            Classes = { "studio-linked-split" }
        };
        AvaloniaObject source, design;
        if ( stacked )
        {
            var first = new RowDefinition( new GridLength( ratio, GridUnitType.Star ) )
            {
                MinHeight = minimumHeight
            };
            var last = new RowDefinition( new GridLength( 1 - ratio, GridUnitType.Star ) )
            {
                MinHeight = minimumHeight
            };
            grid.RowDefinitions.Add( first );
            grid.RowDefinitions.Add( new RowDefinition( new GridLength( dividerWidth ) ) );
            grid.RowDefinitions.Add( last );
            source = first;
            design = last;
            grid.SizeChanged += ( _, _ ) => first.MinHeight = last.MinHeight = Math.Max( minimumHeight, ( grid.Bounds.Height - dividerWidth ) * DocumentViewState.MinimumSplitRatio );
        }
        else
        {
            var first = new ColumnDefinition( new GridLength( ratio, GridUnitType.Star ) )
            {
                MinWidth = minimumWidth
            };
            var last = new ColumnDefinition( new GridLength( 1 - ratio, GridUnitType.Star ) )
            {
                MinWidth = minimumWidth
            };
            grid.ColumnDefinitions.Add( first );
            grid.ColumnDefinitions.Add( new ColumnDefinition( new GridLength( dividerWidth ) ) );
            grid.ColumnDefinitions.Add( last );
            source = first;
            design = last;
            grid.SizeChanged += ( _, _ ) => first.MinWidth = last.MinWidth = Math.Max( minimumWidth, ( grid.Bounds.Width - dividerWidth ) * DocumentViewState.MinimumSplitRatio );
        }
        GridLength Length( AvaloniaObject definition ) => stacked ? ( ( RowDefinition ) definition ).Height : ( ( ColumnDefinition ) definition ).Width;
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
            ResizeDirection = stacked ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Focusable = true,
            KeyboardIncrement = 16,
            DragIncrement = 1,
            Classes = { "studio-linked-divider" }
        };
        AutomationProperties.SetName( divider, UiText.ResizeCodeAndDesignPanes );
        var help = stacked ? "Drag or use Up/Down arrow keys to resize. Home or double-click balances the panes." : "Drag or use Left/Right arrow keys to resize. Home or double-click balances the panes.";
        Explain( divider, help );
        void Remember( object? sender, AvaloniaPropertyChangedEventArgs args )
        {
            if ( args.Property != ( stacked ? RowDefinition.HeightProperty : ColumnDefinition.WidthProperty ) )
                return;
            var first = Length( source );
            var last = Length( design );
            var total = first.Value + last.Value;
            if ( first.IsStar && last.IsStar && total > 0 )
            {
                view.SplitRatio = DocumentViewState.NormalizeSplit( first.Value / total );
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
        Place( grid, SourcePane( SourcePaneKind.Code, UiText.HtmlSourceHeading, path, code ), 0, 0 );
        Place( grid, divider, stacked ? 1 : 0, stacked ? 0 : 1 );
        Place( grid,
            SourcePane( SourcePaneKind.Design, DesignSourceCaption, buffers.All( b => b.ReadOnly ) ? UiText.ReadOnlyOriginal : UiText.EditableSharedDraft, preview ),
            stacked ? 2 : 0,
            stacked ? 0 : 2 );
        return grid;
    }
}
