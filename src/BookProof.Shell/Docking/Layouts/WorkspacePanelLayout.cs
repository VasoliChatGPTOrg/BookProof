using Vipl.BookProof.Shell.Panels;
using static Vipl.BookProof.Shell.Panels.DocumentSurface;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>Remembers side widths while collapsed and keeps the document and bottom tools within the visible workspace.</summary>
public sealed class WorkspacePanelLayout( Grid body, DocumentSurface document, Control navigator, Control inspector, StyledElement owner )
{
    private GridLength _navigatorPanelWidth = body.ColumnDefinitions[ 0 ].Width;
    private GridLength _inspectorPanelWidth = body.ColumnDefinitions[ 4 ].Width;

    public double NavigatorWidth => Width( 0, _navigatorPanelWidth, WorkspaceToolLayout.DefaultNavigatorWidth );

    public double InspectorWidth => Width( 4, _inspectorPanelWidth, WorkspaceToolLayout.DefaultInspectorWidth );

    private double Width( int column, GridLength remembered, double fallback ) =>
        body.ColumnDefinitions[ column ].Width.Value > 0 ? body.ColumnDefinitions[ column ].Width.Value : remembered.IsAbsolute ? remembered.Value : fallback;

    /// <summary>Whether the bottom tools leave their height to the document for now, although they stay open (#573). Asking for one of them unfolds them.</summary>
    public bool BottomFolded { get; set; }

    /// <summary>Whether a person sees the bottom tools: they are open, and neither folded nor behind the one panel that a phone shows.</summary>
    public bool BottomShown => document.Bottom.IsVisible && document.Root.RowDefinitions[ DocumentToolRow ].MaxHeight > 0;

    public void RestoreWidths( WorkspaceToolLayout tools )
    {
        _navigatorPanelWidth = new( tools.NavigatorWidth );
        _inspectorPanelWidth = new( tools.InspectorWidth );
        body.ColumnDefinitions[ 0 ].Width = _navigatorPanelWidth;
        body.ColumnDefinitions[ 4 ].Width = _inspectorPanelWidth;
    }

    public void SetBottom( bool visible, double height )
    {
        document.Bottom.IsVisible = visible;
        document.Root.RowDefinitions[ DocumentToolRow ].Height = new( visible ? height : 0 );
        ShowBottomDivider( document.Root, visible );
    }

    public void ShowBottom( WorkspaceToolLayout? tools )
    {
        var current = document.Root.RowDefinitions[ DocumentToolRow ].Height;
        BottomFolded = false;
        document.Bottom.IsVisible = true;
        if ( current.Value < WorkspaceToolLayout.MinimumBottomHeight )
        {
            document.Root.RowDefinitions[ DocumentToolRow ].Height = new( tools?.BottomHeight ?? WorkspaceToolLayout.DefaultBottomHeight );
        }
        ShowBottomDivider( document.Root, true );
    }

    private const double BottomDividerHeight = 5;

    private static void ShowBottomDivider( Grid editor, bool visible )
    {
        editor.RowDefinitions[ DocumentToolDividerRow ].Height = new( visible ? BottomDividerHeight : 0 );
        foreach ( var splitter in editor.Children.OfType<GridSplitter>().Where( splitter => Grid.GetRow( splitter ) == DocumentToolDividerRow ) )
        {
            splitter.IsVisible = visible;
        }
    }

    public void Arrange<TWindow>( double width, WorkspaceState state, DockLayout<TWindow>? dock, bool maximized ) where TWindow : ContentControl, IFloatingTool
    {
        var triple = state is { Mode: WorkMode.Compare, ThreeWay: true };
        var hideNavigator = maximized || dock?.Count( DockRegion.Left ) == 0 || width < StudioLayout.Number( "Shell.NavigatorHideBelow" ) && !state.NavigatorPinned;
        var hideInspector = maximized || dock?.Count( DockRegion.Right ) == 0 || state.InspectorHidden || ( width < StudioLayout.Number( "Shell.InspectorHideBelow" ) || triple ) && !state.InspectorPinned;
        var hideBottom = false;
        if ( StudioLayout.Metric<bool>( "Shell.SingleToolPanel", owner ) )
        {
            ( hideNavigator, hideInspector, hideBottom ) = OneToolPanel( hideNavigator, hideInspector, dock );
        }

        SuppressBottomTools( hideBottom || BottomFolded );
        ConstrainPanelWidths( width, hideNavigator, hideInspector );
        ApplyPanel( navigator, 0, 1, hideNavigator, ref _navigatorPanelWidth );
        ApplyPanel( inspector, 4, 3, hideInspector, ref _inspectorPanelWidth );
    }

    /// <summary>
    /// Issue #573: a phone shows one tool panel at a time. The region of the most recently selected panel keeps its place;
    /// without one, the navigator comes before the inspector and both before the bottom tools.
    /// </summary>
    private ( bool HideNavigator, bool HideInspector, bool HideBottom ) OneToolPanel<TWindow>( bool hideNavigator, bool hideInspector, DockLayout<TWindow>? dock ) where TWindow : ContentControl, IFloatingTool
    {
        var bottomShown = document.Bottom.IsVisible && dock?.Count( DockRegion.Bottom ) != 0;
        var preferred = dock?.LastSelectedId is { } selected && !dock.IsFloating( selected ) ? dock.RegionFor( selected ) : ( DockRegion? ) null;
        return SinglePanel( hideNavigator, hideInspector, bottomShown, preferred );
    }

    public static ( bool HideNavigator, bool HideInspector, bool HideBottom ) SinglePanel( bool hideNavigator, bool hideInspector, bool bottomShown, DockRegion? preferred )
    {
        var shown = preferred switch
        {
            DockRegion.Left when !hideNavigator => DockRegion.Left,
            DockRegion.Right when !hideInspector => DockRegion.Right,
            DockRegion.Bottom when bottomShown => DockRegion.Bottom,
            _ => !hideNavigator ? DockRegion.Left : !hideInspector ? DockRegion.Right : DockRegion.Bottom
        };
        return ( shown != DockRegion.Left, shown != DockRegion.Right, shown != DockRegion.Bottom );
    }

    /// <summary>
    /// Folds the bottom tools away without changing whether they are open or how tall they are, so that the saved tool
    /// layout and the other form factors keep them as the reader left them.
    /// </summary>
    private void SuppressBottomTools( bool suppress )
    {
        var editor = document.Root;
        var limit = suppress ? 0 : double.PositiveInfinity;
        editor.RowDefinitions[ DocumentToolRow ].MaxHeight = limit;
        editor.RowDefinitions[ DocumentToolDividerRow ].MaxHeight = limit;
        // Neither the keyboard nor a screen reader may enter tools that nobody sees.
        if ( document.Bottom.Content is Control tools )
        {
            tools.IsVisible = !suppress;
        }
    }

    private void ConstrainPanelWidths( double width, bool hideNavigator, bool hideInspector )
    {
        var left = hideNavigator ? 0 : body.ColumnDefinitions[ 0 ].Width.Value > 0 ? body.ColumnDefinitions[ 0 ].Width.Value : _navigatorPanelWidth.Value;
        var right = hideInspector ? 0 : body.ColumnDefinitions[ 4 ].Width.Value > 0 ? body.ColumnDefinitions[ 4 ].Width.Value : _inspectorPanelWidth.Value;
        var leftMinimum = StudioLayout.Number( "Shell.NavigatorMinimum" );
        var rightMinimum = StudioLayout.Number( "Shell.InspectorMinimum" );
        var minimumBudget = leftMinimum + rightMinimum;
        var budget = Math.Max( minimumBudget, width - StudioLayout.Number( "Shell.MinimumDocumentWidth" ) );
        if ( left + right <= budget )
            return;
        var minimum = ( left > 0 ? leftMinimum : 0 ) + ( right > 0 ? rightMinimum : 0 );
        var extra = Math.Max( 0, budget - minimum );
        var requested = Math.Max( 0, left - leftMinimum ) + Math.Max( 0, right - rightMinimum );
        if ( left > 0 )
        {
            _navigatorPanelWidth = new( Fit( left, leftMinimum ) );
            body.ColumnDefinitions[ 0 ].Width = _navigatorPanelWidth;
        }
        if ( !( right > 0 ) )
            return;
        _inspectorPanelWidth = new( Fit( right, rightMinimum ) );
        body.ColumnDefinitions[ 4 ].Width = _inspectorPanelWidth;

        return;

        double Fit( double value, double min ) => min + ( requested > 0 ? extra * Math.Max( 0, value - min ) / requested : 0 );
    }

    private void ApplyPanel( Control panel, int column, int gutter, bool hide, ref GridLength remembered )
    {
        var definition = body.ColumnDefinitions[ column ];
        switch ( hide )
        {
            case true when definition.Width.Value > 0:
                remembered = definition.Width;
                definition.Width = new( 0 );
                break;
            case false when definition.Width.Value == 0:
                definition.Width = remembered;
                break;
        }

        panel.IsVisible = !hide && definition.Width.Value > 0;
        body.ColumnDefinitions[ gutter ].Width = new( panel.IsVisible ? StudioLayout.Number( "Shell.Divider" ) : 0 );
        foreach ( var divider in body.Children.OfType<GridSplitter>().Where( s => Grid.GetColumn( s ) == gutter ) )
        {
            divider.IsVisible = panel.IsVisible;
        }
    }
}
