using Avalonia.Automation;
using Avalonia.Input;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>A source column may shrink to this share of an even split before its preferred minimum applies.</summary>
    private const double SourceColumnMinimumShare = .6;

    private Action? _balanceSourceColumns;

    private Grid ComparisonColumns( IReadOnlyList<Control> panes )
    {
        var count = panes.Count;
        var dividerWidth = StudioLayout.Number( "Shell.Divider" );
        var minimumWidth = StudioLayout.Number( "SourcePane.MinimumWidth" );
        var preferredMinimum = StudioLayout.Number( "SourcePane.PreferredMinimumWidth" );
        var weights = State.SourcePaneWeights( count );
        var balancing = false;
        var grid = new Grid
        {
            Classes = { "studio-source-columns" }
        };
        var columns = new List<ColumnDefinition>();
        var names = count == 3 ? new[]
        {
            UiText.PDF, SideCaption( BookSide.Original ), SideCaption( BookSide.Revision )
        } : new[] { SideCaption( BookSide.Original ), SideCaption( BookSide.Revision ) };
        for ( var i = 0; i < count; i ++ )
        {
            if ( i > 0 )
            {
                grid.ColumnDefinitions.Add( new ColumnDefinition( new GridLength( dividerWidth ) ) );
            }

            var column = new ColumnDefinition( new GridLength( weights[ i ], GridUnitType.Star ) )
            {
                MinWidth = minimumWidth
            };
            columns.Add( column );
            grid.ColumnDefinitions.Add( column );
            Place( grid, panes[ i ], 0, i * 2 );
        }
        void Remember()
        {
            if ( balancing || count < 2 || columns.Any( c => !c.Width.IsStar ) )
                return;
            var sum = columns.Sum( c => c.Width.Value );
            if ( sum <= 0 )
                return;
            var current = columns.Select( c => c.Width.Value / sum ).ToList();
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
                Remember();
            }
        }
        void Balance()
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
            Remember();
        }
        foreach ( var column in columns )
        {
            column.PropertyChanged += Changed;
        }

        grid.SizeChanged += ( _, _ ) =>
        {
            foreach ( var column in columns )
            {
                column.MinWidth = Math.Min( preferredMinimum, Math.Max( minimumWidth, ( grid.Bounds.Width - dividerWidth * ( count - 1 ) ) / count * SourceColumnMinimumShare ) );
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
                Classes = { "studio-linked-divider" }
            };
            AutomationProperties.SetName( divider, UiText.Format( UiText.ResizeAndSourceColumns, names[ i - 1 ], names[ i ] ) );
            const string help = "Drag or use Left/Right arrow keys to resize. Home or double-click balances all source columns.";
            Explain( divider, help );
            divider.KeyDown += ( _, e ) =>
            {
                if ( e.Key == Key.Home )
                {
                    Balance();
                    e.Handled = true;
                }
            };
            divider.DoubleTapped += ( _, e ) =>
            {
                Balance();
                e.Handled = true;
            };
            Place( grid, divider, 0, i * 2 - 1 );
        }
        _balanceSourceColumns = count > 1 ? Balance : null;
        Views.Register( () =>
        {
            foreach ( var column in columns )
            {
                column.PropertyChanged -= Changed;
            }
            _balanceSourceColumns = null;
        } );
        return grid;
    }

    private Grid? ActiveSourceColumns => EditorHost.Content is Grid grid && grid.Classes.Contains( "studio-source-columns" ) && grid.ColumnDefinitions.Count > 1 ? grid : null;

    private void UpdateSourceColumnCommands()
    {
        foreach ( var id in new[] { "balance-source-columns", "focus-source-divider" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                var reason = CommandUnavailable( id );
                control.IsEnabled = reason is null;
                ToolTip.SetTip( control, reason ?? UiText.ResizeVisibleSourcesHelp );
            }
        }
    }

    private void BalanceSourceColumns()
    {
        if ( ActiveSourceColumns is null )
        {
            GlobalStatus.Text = UiText.ShowAtLeastTwoSourceColumnsFirst;
            return;
        }
        _balanceSourceColumns?.Invoke();
        GlobalStatus.Text = UiText.SourceColumnsBalanced;
    }

    private void FocusSourceDivider()
    {
        if ( ActiveSourceColumns is null )
        {
            GlobalStatus.Text = UiText.ShowAtLeastTwoSourceColumnsFirst;
            return;
        }
        ActiveSourceColumns.Children.OfType<GridSplitter>().FirstOrDefault()?.Focus();
    }

    private void HideInspector()
    {
        State.InspectorHidden = true;
        State.InspectorPinned = false;
        ApplyResponsiveWorkspace();
        GlobalStatus.Text = UiText.InspectorHiddenPanelsOrSearchCommandsCanShowIt;
    }
}
