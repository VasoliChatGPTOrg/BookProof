namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Layout changes rebuild the surfaces. Guide changes only repaint the open editors.</summary>
public sealed record DocumentFlowActions( Func<Task> Refresh, Func<BookViewScope, Task> SetScope, Action ApplyBoundaries,
    Action ApplyGuides, Action<string> Notify );

public readonly record struct PageBreakChoice( string Id, PageBreakDisplay Display );

/// <param name="printShown">Whether the pages of the print stand in the place of the editors, where the ruler measures them in every editor view (#757).</param>
public sealed class DocumentFlowCommands( Func<DocumentSurfacesSession?> current, Func<bool> pdfFocused, Func<bool> designVisible, Func<string, string> text,
    Func<bool>? printShown = null )
{
    private const string Pages = "pages";
    private const string Continuous = "continuous";
    private const string Zigzag = "page-breaks-zigzag";
    private const string Line = "page-breaks-line";
    private const string Hidden = "page-breaks-hidden";
    private const string Markers = "toggle-page-markers";
    private const string Chapter = "current-html";
    private const string Book = "entire-epub";
    private const string Ruler = "ruler";
    private const string Marks = "formatting-marks";
    private const string Whitespace = "whitespace";

    internal static IEnumerable<string> EditorContextCommands =>
        [ "show-blocks", "show-formatting", "show-ocr-diffs", Marks, Whitespace, Chapter, Book, Continuous, .. Breaks.Select( choice => choice.Id ) ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Layout { get; } = [
        ( Pages, "Pages", "pages" ),
        ( Continuous, "ContinuousLayout", "continuous" ),
        ( Zigzag, "PageBreaksZigzag", "pages" ),
        ( Line, "PageBreaksLine", "pages" ),
        ( Hidden, "PageBreaksHidden", "continuous" ),
        ( Chapter, "CurrentHTMLFile", "document" ),
        ( Book, "EntireEPUBView", "book" ),
        ( Ruler, "ToggleDocumentRuler", "ruler" ),
        ( Marks, "FormattingMarks", "paragraph" ),
        ( Whitespace, "Whitespace", "typography" )
    ];

    public static ImmutableArray<PageBreakChoice> Breaks { get; } = [
        new( Zigzag, PageBreakDisplay.Zigzag ),
        new( Line, PageBreakDisplay.Line ),
        new( Hidden, PageBreakDisplay.Hidden )
    ];

    public void Register<T>( CommandRegistry<T> router, DocumentFlowActions actions ) where T : ICommandDeclaration
    {
        router.Register( Pages, () => Change( state => state.Flow = DocumentFlow.Pages ), () => DesignUnavailable( false ) );
        router.Register( Continuous, () => Change( state => state.Flow = DocumentFlow.Continuous ), ScopeUnavailable );
        router.Register( Zigzag, () => ShowBreaks( Zigzag ), BookUnavailable );
        router.Register( Line, () => ShowBreaks( Line ), BookUnavailable );
        router.Register( Hidden, () => ShowBreaks( Hidden ), BookUnavailable );
        router.Register( Markers,
            () => Change( state => state.PageBreaks = state.PageBreaks == PageBreakDisplay.Hidden ? PageBreakDisplay.Zigzag : PageBreakDisplay.Hidden ) );
        router.Register( Ruler, () => Change( state => state.ShowRuler = !state.ShowRuler ), () => printShown?.Invoke() == true ? null : DesignUnavailable( true ) );
        router.Register( Chapter, () => actions.SetScope( BookViewScope.CurrentHtml ), ChapterUnavailable );
        router.Register( Book, () => actions.SetScope( BookViewScope.EntireEpub ), ScopeUnavailable );
        router.Register( Marks, () => ToggleGuide( true, actions ), BookUnavailable );
        router.Register( Whitespace, () => ToggleGuide( false, actions ), BookUnavailable );
        router.Register( "show-formatting", () => Change( state => state.ShowDirectFormatting = !state.ShowDirectFormatting ),
            () => BookUnavailable() ?? ( designVisible() ? null : text( "DirectFormattingRequiresDesign" ) ) );
        router.Register( "show-ocr-diffs", () => Change( state => state.ShowOcrDifferences = !state.ShowOcrDifferences ), OcrUnavailable );
        router.Register( "show-blocks", () => ToggleBlocks( actions.ApplyBoundaries ),
            () => BookUnavailable() ?? ( designVisible() ? null : text( "BlockBoundariesRequireDesign" ) ) );
        return;

        Task ShowBreaks( string id ) => Change( state => state.PageBreaks = Breaks.Single( row => row.Id == id ).Display );

        Task Change( Action<WorkspaceState> update )
        {
            if ( current()?.Editing is not { } session )
                return Task.CompletedTask;
            update( session.Workspace );
            return actions.Refresh();
        }
    }

    private string? BookUnavailable() =>
        !pdfFocused() && current()?.Editing is { } session && session.BookFor( session.Workspace.ActiveSide ) is not null
            ? null : text( "SelectABookSourceFirst" );

    private string? PdfUnavailable() => pdfFocused() ? text( "SelectAnEPUBSourceToChangeItsEditorOr" ) : null;

    private string? ScopeUnavailable() => PdfUnavailable() ?? BookUnavailable();

    private string? ChapterUnavailable() => PdfUnavailable() ??
        ( current()?.Editing?.Workspace.Mode == WorkMode.Compare ? text( "CompareReadsWholeBooks" ) : BookUnavailable() );

    private string? DesignUnavailable( bool ruler )
    {
        if ( PdfUnavailable() is { } refusal )
            return refusal;
        if ( current()?.Editing is not { Workspace: { } state } session || session.BookFor( state.ActiveSide )?.FindDocument( state.ActivePath ) is null )
            return ruler ? text( "TheRulerIsAvailableInDesignOrSplit" ) : text( "UseDesignOrSplitInABookSource" );
        if ( state.Editor != EditorView.Code )
            return null;
        return ruler ? text( "TheRulerIsAvailableInDesignOrSplit" ) : text( "PagesAreAvailableInDesignOrSplitViewCode" );
    }

    private string? OcrUnavailable()
    {
        if ( BookUnavailable() is { } refusal )
            return refusal;
        if ( current()?.Editing?.Workspace.Mode != WorkMode.Compare )
            return text( "OcrDifferencesRequireCompare" );
        return designVisible() ? null : text( "OcrDifferencesRequireDesign" );
    }

    private void ToggleBlocks( Action apply )
    {
        if ( current()?.Editing?.Workspace is not { } state )
            return;
        state.ShowBlockBoundaries = !state.ShowBlockBoundaries;
        apply();
    }

    private void ToggleGuide( bool marks, DocumentFlowActions actions )
    {
        if ( current()?.Editing?.Workspace is not { } state )
            return;
        if ( marks )
        {
            state.ShowFormattingMarks = !state.ShowFormattingMarks;
        }
        else
        {
            state.ShowWhitespace = !state.ShowWhitespace;
        }
        actions.ApplyGuides();
        var status = marks
            ? state.ShowFormattingMarks ? text( "FormattingMarksShown" ) : text( "FormattingMarksHidden" )
            : state.ShowWhitespace ? text( "WhitespaceShown" ) : text( "WhitespaceHidden" );
        actions.Notify( status );
    }
}
