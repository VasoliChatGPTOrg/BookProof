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

    private ImmutableArray<string> _styleManagementCommands = [];
    private ImmutableArray<string> _styleSelectionCommands = [];

    private void RegisterStyleCommands()
    {
        SessionViews.Add( ObserveDraftStyles );
        Activity.WaitWhenSettled( () => _draftStylePass );
        StyleCommands styles = new( RevisionUnavailable,
            () => FileWriteInProgress ? ShellText.WaitForTheCurrentFileWriteToFinish : null,
            CanApplyNamedStyle,
            () => _selectedStyleId );
        styles.Register( _commandRouter, StyleWorkflows, StyleInspector, ParagraphWorkflows, OptimizeStylesAsync );
        _styleManagementCommands = styles.LibraryCommands;
        _styleSelectionCommands = styles.SelectionCommands;
    }
}
