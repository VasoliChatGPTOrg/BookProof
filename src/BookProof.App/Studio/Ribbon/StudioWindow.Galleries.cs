using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private FormattingGallery Galleries => field ??= new( FormattingAdapter, DesignWorkflows, Events );

    // The block choice names each element as a reader knows it; the command still receives the tag.
    private readonly ComboBox _homeBlock = new()
    {
        ItemsSource = HtmlGrammar.StyleBlocks,
        ItemTemplate = new FuncDataTemplate<string>( ( tag, _ ) => ChromeText( BlockCaption( tag ) ) ),
        Classes = { StudioClasses.Choice, StudioClasses.BlockChoice }
    };

    private static string BlockCaption( string? tag )
    {
        if ( tag is null or HtmlTags.Paragraph )
            return ControlsText.Paragraph;
        var style = BookStyles.Defaults.FirstOrDefault( candidate => candidate.Id == BookStyles.DefaultIdFor( tag ) );
        return style is null ? tag : BookStyles.DisplayName( style );
    }

    private ComboBox RibbonBlockChoice()
    {
        Describe( _homeBlock, UiText.ChangeParagraphTag );
        _homeBlock.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingParagraphTag.Suppressed && _homeBlock.SelectedItem is string tag )
            {
                _homeBlock.AfterDropDownCloses( () => StartCommand( ParagraphPropertyWorkflows.TagPrefix + tag ) );
            }
        };
        return _homeBlock;
    }

    /// <summary>An action row of an expanded gallery: its glyph and label, enabled by the command's real availability.</summary>
    private Button GalleryListAction( string id, string title, string icon, Flyout flyout ) =>
        GalleryListAction( id, title, flyout, Row( Glyph( icon ), Text( title ) ) );

    private Button GalleryListAction( string id, string title, Flyout flyout, Control content )
    {
        var button = new Button
        {
            Tag = id,
            Content = content,
            IsEnabled = CommandUnavailable( id ) is null,
            Classes = { StudioClasses.Command, StudioClasses.GalleryListAction }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => Events.Start( async () =>
        {
            Galleries.ClearPreview();
            flyout.Hide();
            await ExecuteAsync( id );
        } );
        return button;
    }
}
