using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Action? _balanceSourceColumns;
    private Grid ComparisonColumns( IReadOnlyList<Control> panes )
    {
        var count = panes.Count;
        var weights = State.SourcePaneWeights( count );
        var balancing = false;
        var grid = new Grid
        {
            Classes =
            {
                "studio-source-columns"
            }
        };
        var columns = new List<ColumnDefinition>( );
        var names = count == 3 ? new[ ]
        {
            "PDF",
            "Original",
            "Revision"
        }:new[ ]
        {
            "Original",
            "Revision"
        };
        for ( var i = 0; i < count; i ++ )
        {
            if ( i > 0 )
            {
                grid.ColumnDefinitions.Add( new ColumnDefinition( new GridLength( 5 ) ) );
            }

            var column = new ColumnDefinition( new GridLength( weights[ i ], GridUnitType.Star ) )
            {
                MinWidth = 96
            };
            columns.Add( column );
            grid.ColumnDefinitions.Add( column );
            Place( grid, panes[ i ], 0, i * 2 );
        }
        void Remember( )
        {
            if ( balancing || count < 2 || columns.Any( c=>! c.Width.IsStar ) )
                return;
            var sum = columns.Sum( c=>c.Width.Value );
            if ( sum <= 0 )
                return;
            var current = columns.Select( c=>c.Width.Value / sum ).ToList( );
            if ( count == 3 )
            {
                State.ThreeWayPaneWeights = current;
            }
            else
            {
                State.TwoWayPaneWeights = current;
            }
        }
        void Changed( object? sender, AvaloniaPropertyChangedEventArgs args )
        {
            if ( args.Property == ColumnDefinition.WidthProperty )
            {
                Remember( );
            }
        }
        void Balance( )
        {
            balancing = true;
            try
            {
                foreach ( var column in columns )
                {
                    column.Width = new( 1, GridUnitType.Star );
                }
            }
            finally
            {
                balancing = false;
            }
            Remember( );
        }
        foreach ( var column in columns )
        {
            column.PropertyChanged += Changed;
        }

        grid.SizeChanged += ( _, _ )=>
        {
            foreach ( var column in columns )
            {
                column.MinWidth = Math.Min( 180, Math.Max( 96, ( grid.Bounds.Width - 5 * ( count - 1 ) ) / count * .6 ) );
            }
        };
        for ( var i = 1; i < count; i ++ )
        {
            var divider = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Columns,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                Focusable = true,
                KeyboardIncrement = 24,
                DragIncrement = 1,
                Classes =
                {
                    "studio-linked-divider"
                }
            };
            AutomationProperties.SetName( divider, $"Resize {names[ i - 1 ]} and {names[ i ]} source columns" );
            const string help = "Drag or use Left/Right arrow keys to resize. Home or double-click balances all source columns.";
            Explain( divider, help );
            divider.KeyDown += ( _, e )=>
            {
                if ( e.Key == Key.Home )
                {
                    Balance( );
                    e.Handled = true;
                }
            };
            divider.DoubleTapped += ( _, e )=>
            {
                Balance( );
                e.Handled = true;
            };
            Place( grid, divider, 0, i * 2 - 1 );
        }
        _balanceSourceColumns = count > 1 ? Balance:null;
        RegisterViewCleanup( ( )=>
        {
            foreach ( var column in columns )
            {
                column.PropertyChanged -= Changed;
            }
            _balanceSourceColumns = null;
        } );
        return grid;
    }
    private Grid? ActiveSourceColumns=>EditorHost.Content is Grid grid && grid.Classes.Contains( "studio-source-columns" ) && grid.ColumnDefinitions.Count > 1 ? grid:null;
    private void UpdateSourceColumnCommands( )
    {
        foreach ( var id in new[ ]
        {
            "balance-source-columns",
            "focus-source-divider"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                var reason = CommandUnavailable( id );
                control.IsEnabled = reason == null;
                ToolTip.SetTip( control, reason ?? "Resize the visible sources without replacing their editors." );
            }
        }
    }
    private void BalanceSourceColumns( )
    {
        if ( ActiveSourceColumns == null )
        {
            GlobalStatus.Text = "Show at least two source columns first.";
            return;
        }
        _balanceSourceColumns?.Invoke( );
        GlobalStatus.Text = "Source columns balanced";
    }
    private void FocusSourceDivider( )
    {
        if ( ActiveSourceColumns == null )
        {
            GlobalStatus.Text = "Show at least two source columns first.";
            return;
        }
        ActiveSourceColumns.Children.OfType<GridSplitter>( ).FirstOrDefault( )?.Focus( );
    }
    private void HideInspector( )
    {
        State.InspectorHidden = true;
        State.InspectorPinned = false;
        ApplyResponsiveWorkspace( );
        GlobalStatus.Text = "Inspector hidden · Panels or Search commands can show it again";
    }
}
