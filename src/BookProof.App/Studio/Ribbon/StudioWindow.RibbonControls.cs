using Vipl.BookProof.App.Shell.Ribbon;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Edit;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private RibbonGroup? CreateGroup( RibbonSection section )
    {
        var content = section.Create();
        List<Control> controls = [ .. content.Items.Select( CreateRibbonControl ) ];
        if ( content.CommandSurface is { } surface )
        {
            controls.AddRange( StudioCommandCatalog.On( surface ).Select( command => RibbonSmall( command.Id, command.Title, command.Icon! ) ) );
        }
        return controls.Count == 0 ? null : Group( content.Caption, content.Priority, [ .. controls ] );
    }

    private Control CreateRibbonControl( RibbonItem item ) => item switch
    {
        RibbonColumn column => Column( [ .. column.Items.Select( CreateRibbonControl ) ] ),
        RibbonRow row => Row( [ .. row.Items.Select( CreateRibbonControl ) ] ),
        RibbonButton button => CreateRibbonButton( button ),
        RibbonChoiceMenu menu => CreateRibbonMenu( menu ),
        RibbonSplitButton split => RibbonSplit( split.Id, split.Label, split.Icon, [ .. split.Choices ] ),
        RibbonControl<EditRibbonField> edit => CreateEditField( edit.Placement ),
        RibbonControl<ValidationRibbonField> validation => CreateValidationField( validation.Placement ),
        RibbonControl<PrintRibbonPlacement> print => PrintPlaced( print.Placement ),
        RibbonCheckBox check => RibbonCheck( check.Id, check.Label ),
        RibbonField { Kind: RibbonFieldKind.ComparisonOptions } => CompareOptionsMenu(),
        RibbonField { Kind: RibbonFieldKind.ChangePosition } => _changePosition,
        RibbonField field => CreateReadingField( field.Kind ),
        _ => throw new ArgumentOutOfRangeException( nameof( item ) )
    };

    private Button CreateRibbonMenu( RibbonChoiceMenu menu )
    {
        var button = RibbonMenuButton( menu.Label, menu.Icon, menu.ShowLabel, [ .. menu.Choices ] );
        return menu.ControlName is { } name ? Named( name, button ) : button;
    }

    private Button CreateRibbonButton( RibbonButton button )
    {
        var control = button.Size switch
        {
            RibbonCommandSize.Large => RibbonLarge( button.Id, button.Label, button.Icon, button.Checkable ),
            RibbonCommandSize.Icon => IconCommand( button.Id, button.Label, button.Icon, checkable: button.Checkable ),
            _ => RibbonSmall( button.Id, button.Label, button.Icon, button.Checkable )
        };
        if ( button.Primary )
        {
            control.Classes.Add( StudioClasses.Primary );
        }
        return control;
    }

    private TabItem RibbonTab( StudioRibbonTab id, string title, params RibbonGroup?[] groups )
    {
        var strip = new RibbonStrip();
        strip.Children.AddRange( groups.OfType<RibbonGroup>() );
        strip.Children.AddRange( _runtime.Ribbons.Sections( id ).Select( CreateGroup ).OfType<RibbonGroup>() );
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

    private Button RibbonLarge( string id, string label, string icon, bool checkable = false )
    {
        var button = Cmd( id, label, checkable: checkable );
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
