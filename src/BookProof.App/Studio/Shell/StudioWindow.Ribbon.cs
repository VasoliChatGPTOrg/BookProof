using Avalonia.Layout;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Button[] _compactingActions = [];

    private TabControl BuildRibbon()
    {
        Ribbon.VerticalAlignment = VerticalAlignment.Top;
        Ribbon.ZIndex = 1;
        foreach ( var page in _runtime.Ribbons.Pages )
        {
            Ribbon.Items.Add( RibbonRenderer.Tab( page.Tab, page.Title() ) );
        }

        TabItem[] contextual = [ .. _runtime.Ribbons.ContextTabs.Select( entry => RibbonRenderer.Tab( entry.Tab, entry.Title() ) ) ];
        TabHeader.Attach( contextual, HeaderQuickAccess(), RibbonActions() );
        SelectRibbonTab( State.RibbonTab );
        SetRibbonCollapsed( State.RibbonCollapsed );
        return Ribbon;
    }

    /// <summary>Command search, settings, ribbon collapse, Save and Export stay reachable at the end of the tab row.</summary>
    private StackPanel RibbonActions()
    {
        var search = OutlineCommand( "search-everywhere", NavigationText.SearchEverywhere, "search" );
        search.Classes.Add( StudioClasses.CommandSearch );
        search.HorizontalContentAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip( search, UiText.Format( UiText.SearchEverywhereWithShortcuts, ShortcutConvention.Current.CommandSearchShortcuts ) );
        var collapse = IconCommand( "collapse-ribbon", ShellText.CollapseRibbon, "chevron-down" );
        collapse.Classes.Add( StudioClasses.Markers.RibbonToggle );
        var layouts = LayoutPicker.Create();
        _compactingActions = [ layouts, search ];
        var actions = Row( layouts, search, collapse );
        AddWindowButtons( actions );
        return actions;
    }

    private ContentControl BuildStyleGallery() => _ribbon.Gallery;

    private Button IconCommand( string id, string label, string icon, string surface = StudioClasses.IconCommand, bool checkable = false )
    {
        var button = Cmd( id, label, icon, checkable: checkable );
        button.Content = Glyph( icon );
        button.Classes.Add( surface );
        return button;
    }

    private Button OutlineCommand( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Classes.Remove( StudioClasses.Command );
        button.Classes.Add( StudioClasses.Outline );
        return button;
    }

    private StudioRibbonTab SelectedRibbonTab => SelectedTab( Ribbon, ActiveWorkspace.First );

    private RibbonInteraction RibbonInput => field ??= new( this, Shell, Ribbon, () => State,
        () => ( Commands.GetValueOrDefault( "collapse-ribbon" ) ?? [] ).OfType<Button>() );

    private void SelectRibbonTab( StudioRibbonTab tab )
    {
        var workspace = ActiveWorkspace;
        CustomTabs.ArrangeBuiltIn( Ribbon, workspace );
        RibbonInput.Select( tab, workspace.First, TabHeader.Available );
    }

    private void AttachRibbonActions()
    {
        Deactivated += ( _, _ ) => RibbonInput.PeekRibbon( false );
        RibbonInput.Attach( () =>
        {
            State.RibbonTab = SelectedRibbonTab;
            FollowPrintRibbon();
            TabHeader.Fit();
        } );
    }

    private void SetRibbonCollapsed( bool collapsed ) => RibbonInput.SetRibbonCollapsed( collapsed );
}
