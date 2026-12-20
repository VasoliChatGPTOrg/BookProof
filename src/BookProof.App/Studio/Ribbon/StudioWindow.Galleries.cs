using Avalonia.Controls.Templates;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private FormattingGallery Galleries => field ??= new( FormattingAdapter, DesignWorkflows, Events );

    // The style gallery of a window without a book. The constructor asks through this method: the inspection reports
    // a `field`-backed property that a constructor reads directly as unassigned (CS8602 only there).
    private StyleGalleryPresentation DefaultStyleGallery() => Galleries.BuildStyles( BookStyles.Defaults );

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

    private GalleryActions GalleryRows => field ??= new( Events, CommandUnavailable, () => Galleries.ClearPreview(), ExecuteAsync );
}
