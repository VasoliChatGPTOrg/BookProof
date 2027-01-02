using System.Collections.Immutable;
using Avalonia.Controls;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.Ribbon.Rendering.RibbonControls;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

/// <summary>The active window wires a rendered ribbon to its command router and supplies feature-specific fields.</summary>
public interface IRibbonControlHost
{
    RibbonChoiceValues Values { get; }

    Control Field( RibbonItem item );

    Button Command( string id, string label, string? icon, bool checkable );

    Button Icon( RibbonButton button );

    Button Named( string name, Button button );

    Button Decorate( string id, Button button );

    string? Help( string id );

    /// <summary>The name of a command with its shortcut.</summary>
    string Tip( string id, string name );

    string? Unavailable( string id );

    ( bool Selected, bool Independent )? Choice( string id );

    void Track( string id, Control control );

    void Start( string id );
}

/// <summary>Builds groups, menus and split buttons without importing a workspace or a feature's command implementation.</summary>
public sealed class RibbonControlFactory( IRibbonControlHost host, RibbonContributions contributions )
{
    private RibbonGroup CreateGroup( RibbonSection section )
    {
        var content = section.Create();
        return Group( content.Caption, content.Priority, FirstIcon( content.Items ) ?? RibbonGroup.UnnamedIcon, [ .. content.Items.Select( CreateRibbonControl ) ] );
    }

    /// <summary>The first command whose icon shows a thing stands for its group; an arrow would say nothing about it.</summary>
    private static string? FirstIcon( ImmutableArray<RibbonItem> items ) => items
        .Select( item => item switch
        {
            RibbonColumn column => FirstIcon( column.Items ),
            RibbonRow row => FirstIcon( row.Items ),
            RibbonButton button when !PointsAlongReading( button.Icon ) => button.Icon,
            RibbonChoiceMenu menu => menu.Icon,
            RibbonSplitButton split => split.Icon,
            _ => null
        } )
        .FirstOrDefault( icon => icon is not null );

    public Control CreateRibbonControl( RibbonItem item ) => item switch
    {
        RibbonColumn column => Column( [ .. column.Items.Select( CreateRibbonControl ) ] ),
        RibbonRow row => Row( [ .. row.Items.Select( CreateRibbonControl ) ] ),
        RibbonButton button => CreateRibbonButton( button ),
        RibbonChoiceMenu menu => CreateRibbonMenu( menu ),
        RibbonValueList list => CreateValueList( list ),
        RibbonSplitButton split => RibbonSplit( split ),
        RibbonCheckBox check => RibbonCheck( check.Id, check.Label ),
        _ => host.Field( item )
    };

    private Button CreateRibbonMenu( RibbonChoiceMenu menu )
    {
        var button = RibbonMenuButton( menu.Label, menu.Icon, menu.ShowLabel, [ .. menu.Choices ] );
        return menu.ControlName is { } name ? host.Named( name, button ) : button;
    }

    private Button CreateValueList( RibbonValueList list )
    {
        return host.Values.Trigger( list.Label, ListedChoices( list.ReadValues ), Chosen, showLabel: false );

        string Chosen() => list.ReadValues().FirstOrDefault( value => host.Choice( value.Id )?.Selected == true ).Label ?? "";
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
        if ( button.Name is not { } name )
            return host.Decorate( button.Id, control );
        Describe( control, name );
        ToolTip.SetTip( control, host.Tip( button.Id, name ) );
        return host.Decorate( button.Id, control );
    }

    public TabItem Tab( StudioRibbonTab id, string title )
    {
        return new TabItem
        {
            Header = title,
            Tag = id,
            Content = new RibbonStrip( contributions.Sections( id ).Select( CreateGroup ) )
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
    private string? ReadAvailability( MenuItem item )
    {
        var reason = host.Unavailable( ( string ) item.Tag! );
        item.IsEnabled = reason is null;
        return reason;
    }

    /// <summary>
    /// A context menu of registered commands for the target a list has selected; an empty entry separates groups. Each item
    /// runs its command and reads the command's availability, with the reason as its tooltip, when the menu is requested.
    /// </summary>
    public ContextMenu CommandMenu( IEnumerable<( string Id, string Header )?> entries, Func<bool> closed ) => CommandMenu( entries, closed, null );

    /// <summary>Resolve the requested target before evaluating its commands. Recheck the target when an item is invoked.</summary>
    public ContextMenu CommandMenu( IEnumerable<( string Id, string Header )?> entries, Func<bool> closed, Func<bool>? selectTarget )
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

        menu.Opening += ( _, e ) =>
        {
            // #709. Right-clicking an inactive tab changes which book owns these commands.
            if ( selectTarget?.Invoke() is false || closed() )
            {
                e.Cancel = true;
                return;
            }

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
        menu.Opening += ( _, _ ) => ShowChoices( menu );
        return menu;
    }

    /// <summary>A menu whose choices are listed anew each time it opens. The items belong to that opening only.</summary>
    private MenuFlyout ListedChoices( Func<IEnumerable<( string Label, string Id )>> read )
    {
        var menu = ListedMenu( () => read().Select( choice => Choice( choice.Label, choice.Id ) ) );
        menu.Opening += ( _, _ ) => ShowChoices( menu );
        return menu;

        MenuItem Choice( string label, string id )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id
            };
            item.Click += ( _, _ ) => host.Start( id );
            return item;
        }
    }

    private void ShowChoices( MenuFlyout menu )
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

    private SplitButton RibbonSplit( RibbonSplitButton item )
    {
        var name = item.Name ?? item.Label;
        var split = SplitCommand( item.Id, Column( Glyph( item.Icon ), Text( item.Label ) ), RibbonChoices( [ .. item.Choices ] ) );
        Describe( split, name );
        ToolTip.SetTip( split, host.Tip( item.Id, name ) );
        host.Track( item.Id, split );
        split.Click += ( _, _ ) => host.Start( item.Id );
        return split;
    }
}
