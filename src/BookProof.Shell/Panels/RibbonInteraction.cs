using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>Handles ribbon selection and temporary expansion without depending on a native window.</summary>
public sealed class RibbonInteraction( Control owner, Grid shell, TabControl ribbon, Func<WorkspaceState> current, Func<IEnumerable<Button>> toggles )
{
    private WorkspaceState State => current();

    /// <summary>
    /// Whether the ribbon shows its tabs alone for now, whatever the person chose, because the on-screen keyboard leaves no height for its commands (#573).
    /// </summary>
    public bool Folded
    {
        get;
        set
        {
            field = value;
            shell.RowDefinitions[ 0 ].MaxHeight = value ? StudioLayout.Number( "Ribbon.TabHeight", owner ) : double.PositiveInfinity;
            ShowTabsAlone();
        }
    }

    private void ShowTabsAlone() => ribbon.Classes.Set( StudioClasses.Collapsed, State.RibbonCollapsed || Folded );

    public void Select( StudioRibbonTab tab, StudioRibbonTab first, Func<TabItem, bool> available )
    {
        tab = WorkspaceTabs.NormalizeRibbon( tab );
        // An edition can keep the workspace layout and omit the feature that supplied its first tab.
        var selected = FindAvailableTab( tab ) ?? FindAvailableTab( first ) ?? FindAvailableTab( StudioRibbonTab.View );
        if ( selected is null )
            return;
        selected.IsVisible = true;
        ribbon.SelectedItem = selected;
        return;

        TabItem? FindAvailableTab( StudioRibbonTab id ) =>
            ribbon.Items.OfType<TabItem>().FirstOrDefault( item => Equals( item.Tag, id ) && available( item ) );
    }

    // #709. Keep native arrow movement between tabs. Wrap only at the visible ends of the current header.
    private void NavigateHeader( object? sender, KeyEventArgs e )
    {
        if ( e.KeyModifiers != KeyModifiers.None || e.Key is not ( Key.Home or Key.End or Key.Left or Key.Right ) ||
            e.Source is not TabItem header || !ribbon.Items.Contains( header ) )
            return;

        var tabs = ribbon.Items.OfType<TabItem>().Where( tab => tab is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ).ToArray();
        if ( tabs.Length == 0 )
            return;

        var forward = e.Key == Key.Right != ( ribbon.FlowDirection == FlowDirection.RightToLeft );
        var target = e.Key switch
        {
            Key.Home => tabs[ 0 ],
            Key.End => tabs[ ^ 1 ],
            _ when forward && header == tabs[ ^ 1 ] => tabs[ 0 ],
            _ when !forward && header == tabs[ 0 ] => tabs[ ^ 1 ],
            _ => null
        };
        if ( target is null )
            return;

        e.Handled = true;
        ribbon.SelectedItem = target;
        target.Focus( NavigationMethod.Directional );
    }

    public void Attach( Action selected )
    {
        ribbon.AddHandler( InputElement.KeyDownEvent, NavigateHeader, RoutingStrategies.Tunnel );
        ribbon.SelectionChanged += ( _, e ) =>
        {
            if ( !ReferenceEquals( e.Source, ribbon ) )
                return;
            selected();
            if ( State.RibbonCollapsed && ribbon.IsKeyboardFocusWithin )
            {
                PeekRibbon( true );
            }
        };
        ribbon.AddHandler( InputElement.PointerPressedEvent,
            ( _, e ) =>
        {
            var header = ( e.Source as Visual )?.GetSelfAndVisualAncestors().OfType<TabItem>().FirstOrDefault( t => ribbon.Items.Contains( t ) );
            if ( header is null )
                return;
            switch ( e.ClickCount )
            {
                case 1 when State.RibbonCollapsed:
                    PeekRibbon( true );
                    break;
                case 2:
                    SetRibbonCollapsed( !State.RibbonCollapsed );
                    e.Handled = true;
                    break;
            }
        },
            RoutingStrategies.Tunnel,
            true );
        owner.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) =>
        {
            if ( e.Key == Key.Escape && ribbon.Classes.Contains( StudioClasses.Peeking ) )
            {
                PeekRibbon( false );
                e.Handled = true;
                return;
            }
            if ( e.Key != Key.F1 || !ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
                return;
            e.Handled = true;
            SetRibbonCollapsed( !State.RibbonCollapsed );
        },
            RoutingStrategies.Tunnel,
            true );
        owner.AddHandler( InputElement.PointerPressedEvent,
            ( _, e ) =>
        {
            if ( e.Source is Visual target && !target.GetSelfAndVisualAncestors().Contains( ribbon ) )
            {
                PeekRibbon( false );
            }
        },
            RoutingStrategies.Tunnel,
            true );
        SetRibbonCollapsed( State.RibbonCollapsed );
    }

    public void PeekRibbon( bool open )
    {
        ribbon.Classes.Set( StudioClasses.Peeking, open && State.RibbonCollapsed );
        Grid.SetRowSpan( ribbon, open && State.RibbonCollapsed ? 2 : 1 );
    }

    public void ApplyRibbonHeight() =>
        shell.RowDefinitions[ 0 ].Height = new( StudioLayout.Number( "Ribbon.TabHeight", owner ) + ( State.RibbonCollapsed ? 0 : StudioLayout.Number( "Ribbon.Height", owner ) ) );

    public void SetRibbonCollapsed( bool collapsed )
    {
        State.RibbonCollapsed = collapsed;
        PeekRibbon( false );
        ApplyRibbonHeight();
        ShowTabsAlone();
        var label = collapsed ? ShellText.ExpandRibbon : ShellText.CollapseRibbon;
        foreach ( var button in toggles() )
        {
            var icon = Glyph( "chevron-down" );
            if ( !collapsed )
            {
                icon.RenderTransform = new RotateTransform( 180 );
            }

            button.Content = button.Classes.Contains( StudioClasses.Markers.RibbonToggle ) ? icon : Row( icon, Text( label ) );
            AutomationProperties.SetName( button, label );
            ToolTip.SetTip( button, ControlsText.Format( ShellText.CommandWithShortcut, label, ShortcutConvention.Current.Describe( Key.F1, ShortcutKeys.Command ) ) );
        }
    }
}
