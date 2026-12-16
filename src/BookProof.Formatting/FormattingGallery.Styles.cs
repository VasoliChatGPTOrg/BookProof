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
        var usage = host.Session.Project.After is { } book ? StyleUsage.Counts( book, styles ) : null;
        StylesPanelList.Children.Clear();
        foreach ( var style in styles )
        {
            var name = BookStyles.DisplayName( style );
            var button = CreateStyleButton( style, name, commands );
            button.Content = Row( StyleSpecimenText( style ), Text( name ) );
            var uses = usage?.GetValueOrDefault( style.Id ) ?? 0;
            var count = Text( ControlsText.Format( FormattingText.StyleParagraphCount, uses ), StudioClasses.Muted );
            AutomationProperties.SetName( count, ControlsText.Format( FormattingText.StyleUsageDescription, name, uses ) );
            StylesPanelList.Children.Add( Row( button, count ) );
        }

        _stylesPanelCommands = commands;
    }

    public StyleGalleryPresentation BuildStyles( IReadOnlyList<NamedStyle> styles )
    {
        List<( string Id, Control Control )> commands = [];
        var content = Strip( false );
        var quick = Strip( true );
        return new( content, quick, [ .. commands ] );
        Control Strip( bool forQuickAccess ) => host.Strip( StyleCards( styles, commands ), FormattingText.RibbonMoreStyles, flyout => ExpandedStyles( styles, flyout ), ClearPreview, forQuickAccess );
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
        foreach ( var definition in StyleActions( style ) )
        {
            var command = definition.Id;
            var item = new MenuItem
            {
                Header = definition.Title,
                Tag = command
            };
            host.TrackStyleItem( command, item );
            commands.Add( ( command, item ) );
            menu.Items.Add( item );
        }
        return menu;
    }
}
