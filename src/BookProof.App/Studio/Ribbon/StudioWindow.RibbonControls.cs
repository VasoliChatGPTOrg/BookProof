using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static StackPanel Column( params Control[] controls )
    {
        var panel = new StackPanel
        {
            Classes = { StudioClasses.RibbonStack }
        };
        panel.Children.AddRange( controls );
        return panel;
    }

    private static RibbonGroup Group( string caption, int priority, params Control[] controls )
    {
        var row = Row( controls );
        row.Classes.Add( StudioClasses.RibbonCommands );
        return new( caption, priority, row );
    }

    private RibbonGroup? ModuleRibbonGroup( StudioCommandSurface surface, string title, int priority )
    {
        var controls = StudioCommandCatalog.On( surface ).Select( command => RibbonSmall( command.Id, command.Title, command.Icon! ) ).ToArray();
        return controls.Length == 0 ? null : Group( title, priority, controls );
    }

    private static TabItem RibbonTab( StudioRibbonTab id, string title, params RibbonGroup?[] groups )
    {
        var strip = new RibbonStrip();
        strip.Children.AddRange( groups.OfType<RibbonGroup>() );
        return new TabItem
        {
            Header = title,
            Tag = id,
            Content = strip
        };
    }

    private Button RibbonSmall( string id, string label, string icon, bool checkable = false )
    {
        var button = Cmd( id, label, icon, checkable: checkable );
        button.Classes.Add( StudioClasses.RibbonSmall );
        return button;
    }

    /// <summary>A display option of the ribbon: a check box that shows the option's real state beside its name.</summary>
    private Button RibbonCheck( string id, string label )
    {
        var button = Cmd( id, label, checkable: true );
        button.Content = Row( new Border
        {
            Child = Glyph( "accept" ),
            Classes = { StudioClasses.CheckBox }
        }, Text( label ) );
        button.Classes.AddRange( [ StudioClasses.RibbonSmall, StudioClasses.RibbonCheck ] );
        return button;
    }

    private Button RibbonLarge( string id, string label, string icon )
    {
        var button = Cmd( id, label );
        button.Content = Column( Glyph( icon ), Text( label ) );
        button.Classes.Add( StudioClasses.RibbonLarge );
        if ( id == "accept" )
        {
            Explain( button, UiText.AcceptKeepsTheRevision );
        }
        return button;
    }

    /// <summary>Enables a menu item tagged with a command id when that command is available now, and returns why it is not.</summary>
    private string? ReadAvailability( MenuItem item )
    {
        var reason = CommandUnavailable( ( string ) item.Tag! );
        item.IsEnabled = reason is null;
        return reason;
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
            Track( id, item );
            menu.Items.Add( item );
        }
        menu.Opening += ( _, _ ) =>
        {
            foreach ( var item in menu.Items.OfType<MenuItem>() )
            {
                var id = ( string ) item.Tag!;
                ReadAvailability( item );
                if ( RibbonChoiceState( id ) is not { } selected )
                    continue;
                item.ToggleType = IndependentChoice( id ) ? MenuItemToggleType.CheckBox : MenuItemToggleType.Radio;
                item.IsChecked = selected;
            }
        };
        return menu;
    }

    private Button RibbonMenu( string label, string icon, params ( string Label, string Id )[] options ) => RibbonMenuButton( label, icon, true, options );

    private Button RibbonIconMenu( string label, string icon, params ( string Label, string Id )[] options ) => RibbonMenuButton( label, icon, false, options );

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
        Track( id, split );
        split.Click += ( _, _ ) => StartCommand( id );
        return split;
    }

    private Button PresentationOptionsMenu() => RibbonIconMenu( UiText.Presentation,
        "eye",
        ( UiText.Continuous, "continuous" ),
        ( UiText.RibbonPaginated, "pages" ),
        ( UiText.PageBreaksZigzag, "page-breaks-zigzag" ),
        ( UiText.PageBreaksLine, "page-breaks-line" ),
        ( UiText.PageBreaksHidden, "page-breaks-hidden" ),
        ( UiText.CurrentHtml, "current-html" ),
        ( UiText.EntireEpub, "entire-epub" ),
        ( UiText.Ruler, "ruler" ),
        ( UiText.DarkDocumentPaper, "paper-theme" ),
        ( UiText.CodeAndSplitPreferences, "source-view-preferences" ),
        ( UiText.DocumentViewPreferences, "document-view-preferences" ),
        ( UiText.ResetPaperAndZoom, "reset-document-view" ),
        ( UiText.ContinuousPdfView, "pdf-continuous" ),
        ( UiText.FitWidth, "pdf-fit" ) );
}
