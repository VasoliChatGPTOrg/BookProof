using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.Formatting;

public sealed partial class FormattingGallery
{
    public static IEnumerable<( string Id, string Title )> StyleActions( NamedStyle style )
    {
        var name = BookStyles.DisplayName( style );
        yield return ( StyleCommands.SelectPrefix + style.Id, ControlsText.Format( FormattingText.ApplyNamedStyleCommand, name ) );
        yield return ( StyleCommands.ModifyPrefix + style.Id, ControlsText.Format( FormattingText.ModifyNamedStyleAction, name ) );
        yield return ( StyleCommands.DuplicatePrefix + style.Id, ControlsText.Format( FormattingText.DuplicateNamedStyleAction, name ) );
        yield return ( StyleCommands.RenamePrefix + style.Id, ControlsText.Format( FormattingText.RenameNamedStyleAction, name ) );
        yield return ( StyleCommands.DeletePrefix + style.Id, ControlsText.Format( FormattingText.DeleteNamedStyleAction, name ) );
        yield return ( StyleCommands.UpdatePrefix + style.Id, ControlsText.Format( FormattingText.UpdateStyleToMatchSelection, name ) );
    }

    public void Retire( IEnumerable<( string Id, Control Control )> commands )
    {
        foreach ( var ( id, control ) in commands )
        {
            host.UntrackStyleControl( id, control );
        }
    }

    /// <summary>The Styles panel's live list of the book's styles, with the commands its rows registered.</summary>
    public StackPanel StylesPanelList { get; } = new()
    {
        Name = "StudioStylesPanelList"
    };

    private List<( string Id, Control Control )> _stylesPanelCommands = [];

    /// <summary>
    /// Lists every style of the book in the Styles panel with its name and paragraph count. A row applies its style through the
    /// gallery's own command and offers the gallery's style actions in its context menu.
    /// </summary>
    public void ReplacePanel( IReadOnlyList<NamedStyle> styles )
    {
        Retire( _stylesPanelCommands );
        List<( string Id, Control Control )> commands = [];
        var usage = Usage( styles );
        StylesPanelList.Children.Clear();
        foreach ( var style in styles )
        {
            var name = BookStyles.DisplayName( style );
            var button = CreateStyleButton( style, name, commands );
            button.Content = IconLabel( StyleSpecimenText( style ), Text( name ) );
            var uses = usage?.GetValueOrDefault( style.Id ) ?? 0;
            var count = Text( ControlsText.Format( FormattingText.StyleParagraphCount, uses ), StudioClasses.Muted );
            AutomationProperties.SetName( count, ControlsText.Format( FormattingText.StyleUsageDescription, name, uses ) );
            StylesPanelList.Children.Add( WrappingRow( button, count ) );
        }

        _stylesPanelCommands = commands;
    }

    // Counting walks every document, and the panel is replaced with each change of the view (#62).
    private ( BookRevision Book, IReadOnlyList<NamedStyle> Styles, IReadOnlyDictionary<string, int> Counts )? _usage;

    private IReadOnlyDictionary<string, int>? Usage( IReadOnlyList<NamedStyle> styles )
    {
        if ( host.Session.Project.After is not { } book )
        {
            _usage = null;
            return null;
        }

        if ( _usage is not { } known || !ReferenceEquals( known.Styles, styles ) || !known.Book.MatchesCurrent( book ) )
        {
            _usage = known = ( BookRevision.Capture( book ), styles, StyleUsage.Counts( book, styles ) );
        }

        return known.Counts;
    }

    public StyleGalleryPresentation BuildStyles( IReadOnlyList<NamedStyle> styles )
    {
        List<( string Id, Control Control )> commands = [];
        var content = Strip( false );
        var quick = Strip( true );
        return new( content, quick, [ .. commands ] );
        Control Strip( bool forQuickAccess ) => host.Strip( StyleCards( styles, commands ), _styleCardWidth.Value, FormattingText.RibbonMoreStyles, flyout => ExpandedStyles( styles, flyout ), ClearPreview, forQuickAccess );
    }

    /// <summary>One strip of style cards; every card applies its style, previews it on hover and offers the style's actions.</summary>
    private StackPanel StyleCards( IReadOnlyList<NamedStyle> styles, List<( string Id, Control Control )> commands )
    {
        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.StyleGallery }
        };
        foreach ( var style in styles )
        {
            var button = CreateStyleButton( style, BookStyles.DisplayName( style ), commands );
            button.Content = StyleCardContent( style );
            button.Classes.Remove( StudioClasses.Command );
            button.Classes.Add( StudioClasses.StyleCard );
            AttachStylePreview( button, style );
            cards.Children.Add( button );
        }
        GalleryCards.Resize( cards, _styleCardWidth.Value );
        return cards;
    }

    private Button CreateStyleButton( NamedStyle style, string name, List<( string Id, Control Control )> commands )
    {
        var command = StyleCommands.SelectPrefix + style.Id;
        var button = host.StyleButton( command, name );
        commands.Add( ( command, button ) );
        button.ContextMenu = StyleContextMenu( style, commands );
        button.Classes.Set( StudioClasses.Selected, host.SelectedStyleId == style.Id );
        button.IsEnabled = host.CanApplyStyle;
        return button;
    }

    private ContextMenu StyleContextMenu( NamedStyle style, List<( string Id, Control Control )> commands )
    {
        var menu = new ContextMenu();
        foreach ( var ( command, title ) in StyleActions( style ) )
        {
            var item = new MenuItem
            {
                Header = title,
                Tag = command
            };
            host.TrackStyleItem( command, item );
            commands.Add( ( command, item ) );
            menu.Items.Add( item );
        }
        return menu;
    }
}
