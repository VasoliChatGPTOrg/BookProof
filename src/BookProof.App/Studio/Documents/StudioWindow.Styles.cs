using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string _selectedStyleId = BookStyles.BodyId;

    internal ParagraphSelection? StyleSelection { get; private set; }

    internal StackPanel StylesPanelList => Galleries.StylesPanelList;

    private void ReplaceStyleGallery( IReadOnlyList<NamedStyle> styles )
    {
        Galleries.Retire( _ribbon.CurrentGallery.Commands );
        Galleries.ClearPreview();
        _ribbon.ReplaceGallery( Galleries.BuildStyles( styles ) );
        Galleries.RefreshDesignGallery();
        Galleries.ReplacePanel( styles );
    }

    private ParagraphInspector StyleInspector => field ??= new( FormattingAdapter );

    private void UpdateStyleCatalog()
    {
        var catalog = StyleInspector.CurrentStyleCatalog();
        StyleInspector.Refresh();
        ReplaceStyleGallery( catalog );
    }

    internal void SelectParagraph( SourceBuffer buffer, int index, bool preserveSelection = false ) => StyleInspector.SelectParagraph( buffer, index, preserveSelection );

    private void SelectCodeParagraph( SourceBuffer buffer, int offset ) => StyleInspector.SelectCodeParagraph( buffer, offset );

    private void UpdateStyleInspector() => StyleInspector.Refresh();

    private bool CanApplyNamedStyle() => StyleInspector.CanApplyNamedStyle();

    internal Task CssSourceTask => StyleInspector.CssSourceTask;

    private ImmutableArray<string> _styleManagementCommands = [];
    private ImmutableArray<string> _styleSelectionCommands = [];

    private void RegisterStyleCommands()
    {
        StyleCommands styles = new( RevisionUnavailable,
            () => FileWriteInProgress ? ShellText.WaitForTheCurrentFileWriteToFinish : null,
            CanApplyNamedStyle,
            () => _selectedStyleId );
        styles.Register( _commandRouter,
            new( StyleWorkflows.EditAsync,
                StyleWorkflows.RenameAsync,
                StyleWorkflows.DeleteAsync,
                ShowStyleUsageAsync,
                StyleWorkflows.RemoveUnusedAsync,
                FindStyleInstancesAsync,
                ShowStyleInventoryAsync,
                StyleWorkflows.ReplaceAsync,
                StyleWorkflows.MergeAsync,
                StyleWorkflows.ImportAsync,
                StyleWorkflows.ExportAsync,
                StyleWorkflows.ThemesAsync,
                OptimizeStylesAsync ),
            new( StyleInspector.ApplySelectedStyleAsync, ParagraphWorkflows.UpdateStyleAsync, ParagraphWorkflows.CreateStyleAsync ) );
        _styleManagementCommands = styles.LibraryCommands;
        _styleSelectionCommands = styles.SelectionCommands;
    }

    /// <summary>The source a style use is located in: the valid draft of an open document, else the committed source.</summary>
    private string LiveRevisionSource( Book book, string path ) => Session.FindBuffer( BookSide.Revision, path )?.ValidPreview ?? book.GetDocumentSource( path );

    /// <summary>Lists every use of each style and opens the chosen one.</summary>
    private Task ShowStyleUsageAsync() => OpenStyleUseAsync( usage => Dialogs.StyleUsageAsync( this, UiText.RibbonStyleUsage, usage, _selectedStyleId ) );

    /// <summary>Lists the elements that carry the selected style's class, not elements that merely look alike, and opens the chosen one.</summary>
    private Task FindStyleInstancesAsync() => OpenStyleUseAsync( usage =>
    {
        var selected = usage.FirstOrDefault( entry => entry.Style.Id == _selectedStyleId ) ?? throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists );
        return Dialogs.StyleUsageAsync( this, UiText.Format( FormattingText.StyleInstancesTitle, BookStyles.DisplayName( selected.Style ) ), [ selected ], selected.Style.Id );
    } );

    /// <summary>
    /// Lists every class of the book with its rules, uses and effect (#466), read from the live sources, and opens the
    /// rule or use that was chosen. Documents and stylesheets are read with their valid drafts (#599). A place is only
    /// opened in the source it was found in: a resource that changed meanwhile, or one with an invalid draft, is not
    /// navigated.
    /// </summary>
    private async Task ShowStyleInventoryAsync()
    {
        var session = Session;
        var book = session.Project.After!;
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );

        var selected = BookStyles.Catalog( book ).FirstOrDefault( style => style.Id == _selectedStyleId )?.ClassName;
        var choice = await Dialogs.StyleInventoryAsync( this, new( StyleInventory.Read( book, Source ), name => StyleInventory.Effect( book, name, Source ), selected ) );
        if ( choice is null )
            return;
        // A place holds for the source it was read from: the resource must still read the same, and an invalid draft,
        // whose text is not the one that was read, is not navigated.
        var current = !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( book, session.Project.After ) && book.Resources.ContainsKey( choice.Resource )
            && session.FindBuffer( BookSide.Revision, choice.Resource ) is not { Error: not null } && Live( choice.Resource ) == Source( choice.Resource );
        if ( !current )
        {
            GlobalStatus.Text = FormattingText.StyleUsageContextChanged;
            return;
        }

        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, choice.Resource )
        {
            SourceOffset = choice.SourceOffset,
            BlockIndex = choice.BlockIndex
        } );
        GlobalStatus.Text = UiText.Format( FormattingText.StyleInventoryOpened, choice.Resource );
        return;

        string Live( string path ) => book.FindDocument( path ) is not null ? LiveRevisionSource( book, path ) : session.FindBuffer( BookSide.Revision, path )?.ValidPreview ?? book.GetResourceSource( path );

        string Source( string path ) => sources.TryGetValue( path, out var known ) ? known : sources[ path ] = Live( path );
    }

    /// <summary>
    /// Locates the style uses in the live sources, lets the user choose one and opens it in place, keeping any draft. The
    /// chosen document's source is rechecked after the dialog closes, because a position only holds for the source it
    /// was located in.
    /// </summary>
    private async Task OpenStyleUseAsync( Func<IReadOnlyList<StyleUsageEntry>, Task<StyleUse?>> choose )
    {
        var session = Session;
        var book = session.Project.After!;
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );
        var usage = StyleUsage.Locate( book, BookStyles.Catalog( book ), path => sources[ path ] = LiveRevisionSource( book, path ) );
        var use = await choose( usage );
        if ( use is null )
            return;
        if ( _closed || !ReferenceEquals( Session, session ) || !ReferenceEquals( book, session.Project.After ) || book.FindDocument( use.Path ) is null
            || LiveRevisionSource( book, use.Path ) != sources[ use.Path ] )
        {
            GlobalStatus.Text = FormattingText.StyleUsageContextChanged;
            return;
        }

        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, use.Path )
        {
            SourceOffset = use.SourceOffset,
            BlockIndex = use.BlockIndex
        } );
        GlobalStatus.Text = UiText.Format( FormattingText.StyleUseOpened, use.Path, use.BlockIndex + 1 );
    }
}
