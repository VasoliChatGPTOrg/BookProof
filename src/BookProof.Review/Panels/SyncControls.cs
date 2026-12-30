using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Layout;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Synchronization;

namespace Vipl.BookProof.Review;

public interface ISyncControlsHost
{
    WorkspaceState State { get; }
    IReadOnlyDictionary<string, List<Control>> Commands { get; }
    bool ActionsAttached { get; }
    bool UniformComparison { get; }
    bool HasSplit { get; }
    string? Detail { get; }

    string? SyncUnavailable();

    string? CommandUnavailable( string id );

    void Track( string id, Control control );

    void StartCommand( string id );

    void OnDetach( Action cleanup );

    Button EditorModeButton( string id, string label );
}

/// <summary>Projects synchronization choices into the status menu and dividers of the current comparison.</summary>
public sealed class SyncControls( ISyncControlsHost host, Func<string, string> lookup )
{
    private const string Menu = "sync";

    private WorkspaceState State => host.State;

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration => router.Register( Menu,
        () =>
    {
        var button = host.Commands[ Menu ].OfType<Button>().Single( candidate => candidate.ContextMenu is not null );
        button.ContextMenu!.Open( button );
    } );

    public void ClearDividers() => _dividerSyncControls.Clear();

    public string GroupCaption( SyncPanes group ) => lookup( SyncCommands.Groups.Single( choice => choice.Value == group ).LabelKey );

    /// <summary>A synchronization menu item for a command; items made after the actions are attached also run it and leave with their view.</summary>
    private MenuItem SyncMenuItem( string id, string label, MenuItemToggleType toggle = MenuItemToggleType.None )
    {
        var item = new MenuItem
        {
            Header = label,
            Tag = id,
            ToggleType = toggle
        };
        host.Track( id, item );
        if ( !host.ActionsAttached )
            return item;
        item.Click += ( _, _ ) => host.StartCommand( id );
        host.OnDetach( () => host.Commands[ id ].Remove( item ) );
        return item;
    }

    /// <summary>The synchronization modes, pane groups, Sync now and the Code and Design scrolling link, as one menu.</summary>
    private void FillSyncMenu( ItemCollection items )
    {
        foreach ( var ( id, labelKey, _ ) in SyncCommands.Modes )
        {
            items.Add( SyncMenuItem( id, lookup( labelKey ), MenuItemToggleType.Radio ) );
        }

        items.Add( new Separator() );
        foreach ( var ( id, labelKey, _ ) in SyncCommands.Groups )
        {
            items.Add( SyncMenuItem( id, lookup( labelKey ), MenuItemToggleType.Radio ) );
        }

        items.Add( new Separator() );
        var now = SyncMenuItem( SyncCommands.Now, ReviewText.SyncNow );
        now.InputGesture = new KeyGesture( Key.J, ShortcutConvention.Current.CommandKey | KeyModifiers.Shift );
        items.Add( now );
        items.Add( SyncMenuItem( "split-scroll-link", ReviewText.LinkCodeAndDesignScrolling, MenuItemToggleType.CheckBox ) );
        items.Add( SyncMenuItem( SyncCommands.Smooth, lookup( "SmoothSynchronizedScrolling" ), MenuItemToggleType.CheckBox ) );
    }

    private void UpdateSyncChoices<T>( ImmutableArray<SyncOption<T>> choices, T current ) where T : Enum
    {
        foreach ( var ( id, _, value ) in choices )
        {
            foreach ( var item in ( host.Commands.GetValueOrDefault( id ) ?? [] ).OfType<MenuItem>() )
            {
                item.IsChecked = EqualityComparer<T>.Default.Equals( value, current );
            }
        }
    }

    public Button StatusButton()
    {
        var button = host.EditorModeButton( Menu, ReviewText.Sync );
        var menu = new ContextMenu
        {
            Placement = PlacementMode.TopEdgeAlignedRight
        };
        FillSyncMenu( menu.Items );
        button.ContextMenu = menu;
        return button;
    }

    private readonly List<( Button Sync, Button Lock )> _dividerSyncControls = [];

    /// <summary>
    /// The synchronization control in the middle of a divider between compared panes, where the panes it aligns meet. The sync
    /// button aligns the other panes with the active one now; the lock switches between locked and manual synchronization and
    /// is highlighted while synchronization is locked; the options button opens the synchronization menu. The divider stays
    /// draggable above and below the control.
    /// </summary>
    public Border Divider( bool textPair )
    {
        var sync = DividerSyncButton( "sync", ReviewText.SyncNow, StudioClasses.Markers.DividerSyncNow );
        sync.Click += ( _, _ ) => host.StartCommand( SyncCommands.Now );
        var locked = DividerSyncButton( "lock", ReviewText.SyncLocked, StudioClasses.DividerSyncLock );
        locked.Click += ( _, _ ) => host.StartCommand( State.EffectiveSyncMode == SynchronizationMode.Locked ? SyncCommands.Manual : SyncCommands.Locked );
        var options = DividerSyncButton( "more", ReviewText.SynchronizationOptions, StudioClasses.Markers.DividerSyncOptions );
        var menu = new MenuFlyout
        {
            Placement = PlacementMode.RightEdgeAlignedTop
        };
        FillSyncMenu( menu.Items );
        options.Flyout = menu;
        ToolTip.SetTip( options, ReviewText.SynchronizationOptions );
        _dividerSyncControls.Add( ( sync, locked ) );
        ShowDividerSync( sync, locked );
        Refresh();
        // A pane that is too low for one column of buttons, as on a phone on its side, shows them in two (#573).
        var controls = new WrapPanel
        {
            Orientation = Orientation.Vertical,
            Children = { sync, locked }
        };
        if ( textPair )
        {
            controls.Children.Add( DividerUniformTypography( menu ) );
        }

        controls.Children.Add( options );
        return new Border
        {
            Classes = { StudioClasses.DividerSync },
            Child = controls
        };
    }

    /// <summary>
    /// The A=A switch of a divider between two text panes: it turns uniform comparison typography on and off directly and
    /// stays marked while it is on. Its settings join the divider's options menu. Only the comparison view changes; no
    /// CSS and no draft is touched.
    /// </summary>
    private Button DividerUniformTypography( MenuFlyout options )
    {
        var uniform = new Button
        {
            Content = Text( ReviewText.UniformTypographyMark ),
            Classes = { StudioClasses.DividerUniform }
        };
        AutomationProperties.SetName( uniform, lookup( "UniformTypography" ) );
        uniform.Click += ( _, _ ) => host.StartCommand( ComparisonTools.Uniform );
        var settings = new MenuItem
        {
            Header = lookup( "UniformTypographySettings" ),
            Tag = ComparisonTools.Settings
        };
        settings.Click += ( _, _ ) => host.StartCommand( ComparisonTools.Settings );
        options.Items.Add( new Separator() );
        options.Items.Add( settings );
        options.Opening += ( _, _ ) => settings.IsEnabled = host.CommandUnavailable( ComparisonTools.Settings ) is null;

        _dividerUniformUpdates.Add( UpdateUniformToggle );
        host.OnDetach( () => _dividerUniformUpdates.Remove( UpdateUniformToggle ) );
        UpdateUniformToggle();
        return uniform;

        void UpdateUniformToggle()
        {
            var on = host.UniformComparison;
            uniform.Classes.Set( StudioClasses.Locked, on );
            uniform.IsEnabled = host.CommandUnavailable( ComparisonTools.Uniform ) is null;
            ToolTip.SetTip( uniform, ControlsText.Format( ControlsText.TwoPartDetail, lookup( "UniformTypography" ), on ? lookup( "CommandStateOn" ) : lookup( "CommandStateOff" ) ) );
        }
    }

    private readonly List<Action> _dividerUniformUpdates = [];

    public void RefreshTypography()
    {
        foreach ( var show in _dividerUniformUpdates.ToArray() )
        {
            show();
        }
    }

    private static Button DividerSyncButton( string icon, string name, string role )
    {
        var button = new Button
        {
            Content = Glyph( icon ),
            Classes = { role }
        };
        AutomationProperties.SetName( button, name );
        return button;
    }

    private void ShowDividerSync( Button sync, Button locked )
    {
        var unavailable = host.SyncUnavailable();
        sync.IsEnabled = unavailable is null;
        ToolTip.SetTip( sync, unavailable ?? ReviewText.SyncNowHelp );
        var isLocked = State.EffectiveSyncMode == SynchronizationMode.Locked;
        locked.Classes.Set( StudioClasses.Locked, isLocked );
        ToolTip.SetTip( locked, isLocked ? lookup( "LockedSynchronizationFollowNavigation" ) : lookup( "ManualSynchronizationKeepIndependentPositions" ) );
    }

    public void Refresh()
    {
        var group = State.EffectiveSyncGroup;
        foreach ( var item in ( host.Commands.GetValueOrDefault( "split-scroll-link" ) ?? [] ).OfType<MenuItem>() )
        {
            item.IsVisible = host.HasSplit;
            item.IsChecked = State.IsSplitScrollLinked( State.ActiveSide );
            ToolTip.SetTip( item, ReviewText.LinkViewportsInsideThisSourceChangingThisPreferenceRetains );
        }
        UpdateSyncChoices( SyncCommands.Groups, group );
        UpdateSyncChoices( SyncCommands.Modes, State.EffectiveSyncMode );
        foreach ( var item in ( host.Commands.GetValueOrDefault( SyncCommands.Smooth ) ?? [] ).OfType<MenuItem>() )
        {
            item.IsChecked = State.SmoothSync;
        }

        foreach ( var ( sync, locked ) in _dividerSyncControls )
        {
            ShowDividerSync( sync, locked );
        }

        var unavailable = host.SyncUnavailable();
        foreach ( var control in host.Commands.GetValueOrDefault( SyncCommands.Now ) ?? [] )
        {
            control.IsEnabled = unavailable is null;
            ToolTip.SetTip( control, unavailable ?? ReviewText.SyncNowHelp );
        }
        var text = ControlsText.Format( ReviewText.SyncGroupHelp, SyncModeCaption( State.EffectiveSyncMode ), GroupCaption( group ), host.Detail ?? unavailable ?? ReviewText.SyncIndependenceHelp );
        foreach ( var control in host.Commands.GetValueOrDefault( Menu ) ?? [] )
        {
            Describe( control, ReviewText.SynchronizationOptions, text );
        }
    }

    public static string SyncModeCaption( SynchronizationMode mode ) => mode == SynchronizationMode.Locked ? ReviewText.SyncLocked : ReviewText.SyncManual;
}
