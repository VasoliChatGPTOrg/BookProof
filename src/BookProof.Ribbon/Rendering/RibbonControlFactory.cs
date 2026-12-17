using Avalonia.Controls;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.Ribbon.Rendering.RibbonControls;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

/// <summary>The active window wires a rendered ribbon to its command router and supplies feature-specific fields.</summary>
public interface IRibbonControlHost
{
    IEnumerable<RibbonButton> Buttons( StudioCommandSurface surface );

    Control Field( RibbonItem item );

    Button Command( string id, string label, string? icon, bool checkable );

    Button Icon( RibbonButton button );

    Button Named( string name, Button button );

    Button Decorate( string id, Button button );

    string? Help( string id );

    string? Unavailable( string id );

    ( bool Selected, bool Independent )? Choice( string id );

    void Track( string id, Control control );

    void Start( string id );
}

/// <summary>Builds groups, menus and split buttons without importing a workspace or a feature's command implementation.</summary>
public sealed class RibbonControlFactory( IRibbonControlHost host, RibbonContributions contributions )
{
    private RibbonGroup? CreateGroup( RibbonSection section )
    {
        var content = section.Create();
        List<Control> controls = [ .. content.Items.Select( CreateRibbonControl ) ];
        if ( content.CommandSurface is { } surface )
        {
            controls.AddRange( host.Buttons( surface ).Select( CreateRibbonButton ) );
        }
        return controls.Count == 0 ? null : Group( content.Caption, content.Priority, [ .. controls ] );
    }

    public Control CreateRibbonControl( RibbonItem item ) => item switch
    {
        RibbonColumn column => Column( [ .. column.Items.Select( CreateRibbonControl ) ] ),
        RibbonRow row => Row( [ .. row.Items.Select( CreateRibbonControl ) ] ),
        RibbonButton button => CreateRibbonButton( button ),
        RibbonChoiceMenu menu => CreateRibbonMenu( menu ),
        RibbonSplitButton split => RibbonSplit( split.Id, split.Label, split.Icon, [ .. split.Choices ] ),
        RibbonCheckBox check => RibbonCheck( check.Id, check.Label ),
        _ => host.Field( item )
    };

    private Button CreateRibbonMenu( RibbonChoiceMenu menu )
    {
        var button = RibbonMenuButton( menu.Label, menu.Icon, menu.ShowLabel, [ .. menu.Choices ] );
        return menu.ControlName is { } name ? host.Named( name, button ) : button;
    }

    private Button CreateRibbonButton( RibbonButton button )
    {
        var control = button.Size switch
        {
            RibbonCommandSize.Large => RibbonLarge( button.Id, button.Label, button.Icon, button.Checkable ),
            RibbonCommandSize.Icon => host.Icon( button ),
            _ => RibbonSmall( button.Id, button.Label, button.Icon, button.Checkable )
        };
        if ( button.Primary )
        {
            control.Classes.Add( StudioClasses.Primary );
        }
        return host.Decorate( button.Id, control );
    }

    public TabItem Tab( StudioRibbonTab id, string title )
    {
        var strip = new RibbonStrip();
        strip.Children.AddRange( contributions.Sections( id ).Select( CreateGroup ).OfType<RibbonGroup>() );
        return new TabItem
        {
            Header = title,
            Tag = id,
            Content = strip
        };
    }

    public Button RibbonSmall( string id, string label, string icon, bool checkable = false )
    {
        var button = host.Command( id, label, icon, checkable );
        button.Classes.Add( StudioClasses.RibbonSmall );
        return button;
    }

    /// <summary>A display option of the ribbon: a check box that shows the option's real state beside its name.</summary>
    private Button RibbonCheck( string id, string label )
    {
        var button = host.Command( id, label, null, true );
        button.Content = Row( new Border
        {
            Child = Glyph( "accept" ),
            Classes = { StudioClasses.CheckBox }
        }, Text( label ) );
        button.Classes.AddRange( [ StudioClasses.RibbonSmall, StudioClasses.RibbonCheck ] );
        return button;
    }

    public Button RibbonLarge( string id, string label, string icon, bool checkable = false )
    {
        var button = host.Command( id, label, null, checkable );
        button.Content = Column( Glyph( icon ), Text( label ) );
        button.Classes.Add( StudioClasses.RibbonLarge );
        if ( host.Help( id ) is { } help )
        {
            Explain( button, help );
        }
        return button;
    }

    /// <summary>Enables a menu item tagged with a command id when that command is available now, and returns why it is not.</summary>
    public string? ReadAvailability( MenuItem item )
    {
        var reason = host.Unavailable( ( string ) item.Tag! );
        item.IsEnabled = reason is null;
        return reason;
    }

    /// <summary>
    /// A context menu of registered commands for the target a list has selected; an empty entry separates groups. Each item
    /// runs its command and reads the command's availability, with the reason as its tooltip, when the menu is requested.
    /// </summary>
    public ContextMenu CommandMenu( IEnumerable<( string Id, string Header )?> entries, Func<bool> closed )
    {
        var menu = new ContextMenu();
        foreach ( var entry in entries )
        {
            if ( entry is not var ( id, header ) )
            {
                menu.Items.Add( new Separator() );
                continue;
            }

            var item = new MenuItem
            {
                Header = header,
                Tag = id
            };
            item.Click += ( _, _ ) =>
            {
                if ( !closed() )
                {
                    host.Start( id );
                }
            };
            menu.Items.Add( item );
        }

        menu.Opening += ( _, _ ) =>
        {
            foreach ( var item in menu.Items.OfType<MenuItem>() )
            {
                ToolTip.SetTip( item, ReadAvailability( item ) );
            }
        };
        return menu;
    }

    private MenuFlyout RibbonChoices( ( string Label, string Id )[] options )
    {
        var menu = new MenuFlyout();
        foreach ( var ( label, id ) in options )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id
            };
            host.Track( id, item );
            menu.Items.Add( item );
        }
        menu.Opening += ( _, _ ) =>
        {
            foreach ( var item in menu.Items.OfType<MenuItem>() )
            {
                var id = ( string ) item.Tag!;
                ReadAvailability( item );
                if ( host.Choice( id ) is not { } choice )
                    continue;
                item.ToggleType = choice.Independent ? MenuItemToggleType.CheckBox : MenuItemToggleType.Radio;
                item.IsChecked = choice.Selected;
            }
        };
        return menu;
    }

    public Button RibbonIconMenu( string label, string icon, params ( string Label, string Id )[] options ) => RibbonMenuButton( label, icon, false, options );

    private Button RibbonMenuButton( string label, string icon, bool showLabel, ( string Label, string Id )[] options )
    {
        var button = new Button
        {
            Content = showLabel ? Row( Glyph( icon ), ChromeText( label ), Glyph( "chevron-down" ) ) : Row( Glyph( icon ), Glyph( "chevron-down" ) ),
            Flyout = RibbonChoices( options ),
            Classes = { StudioClasses.Command, StudioClasses.RibbonSmall }
        };
        Describe( button, label );
        return button;
    }

    private SplitButton RibbonSplit( string id, string label, string icon, params ( string Label, string Id )[] options )
    {
        var split = new SplitButton
        {
            Tag = id,
            Content = Column( Glyph( icon ), Text( label ) ),
            Flyout = RibbonChoices( options ),
            Classes = { StudioClasses.RibbonLarge }
        };
        Describe( split, label );
        host.Track( id, split );
        split.Click += ( _, _ ) => host.Start( id );
        return split;
    }
}
