namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal ParagraphSelection? StyleSelection => StyleInspector.StyleSelection;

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

    private void UpdateStyleInspector() => StyleInspector.Refresh();

    private bool CanApplyNamedStyle() => StyleInspector.CanApplyNamedStyle();

    private StyleCommands StyleCommands => field ??= new( RevisionUnavailable,
        () => FileWriteInProgress ? ShellText.WaitForTheCurrentFileWriteToFinish : null, CanApplyNamedStyle, () => StyleInspector.SelectedStyleId );

    private StyleInventoryPanel StyleClasses => field ??= _owned.Add( new StyleInventoryPanel( FormattingAdapter, StyleWorkflows, _names ) );

    private Task ShowStyleClassesAsync()
    {
        StyleClasses.Choose( StyleInspector.SelectedStyleId );
        return FocusToolAsync( FormattingModule.InventoryPane );
    }

    private void ResetStyleClasses() => StyleClasses.Reset();

    private void RegisterStyleCommands()
    {
        SessionViews.Add( ObserveDraftStyles );
        SessionViews.Add( ResetStyleClasses );
        Activity.WaitWhenSettled( () => DraftStyles.Completion );
        var styles = StyleCommands;
        styles.Register( _commandRouter, StyleWorkflows, StyleInspector, ParagraphWorkflows, ShowStyleClassesAsync, OptimizeStylesAsync );
    }
}
