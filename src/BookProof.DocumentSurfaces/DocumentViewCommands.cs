using ViewEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.DocumentSurfaces;

public sealed record SourceViewChoice( double FontSize,
    double Zoom,
    bool Stacked,
    bool Overview = false,
    bool WordWrap = false,
    int IndentationSize = DocumentViewState.DefaultIndentation,
    bool TabsToSpaces = true,
    bool Folding = false,
    bool Guides = false,
    bool MatchBrackets = true )
{
    internal static SourceViewChoice Read( DocumentViewState view, bool stacked ) =>
        new( view.SourceFontSize, view.SourceZoom, stacked, view.ShowSourceOverview, view.SourceWordWrap,
            view.SourceIndentationSize, view.SourceTabsToSpaces, view.SourceFolding, view.SourceIndentationGuides, view.SourceMatchBrackets );

    internal void Apply( DocumentViewState view )
    {
        view.SourceFontSize = DocumentViewState.NormalizeFontSize( FontSize );
        view.SourceZoom = DocumentViewState.NormalizeZoom( Zoom );
        view.ShowSourceOverview = Overview;
        view.SourceWordWrap = WordWrap;
        view.SourceIndentationSize = DocumentViewState.NormalizeIndentation( IndentationSize );
        view.SourceTabsToSpaces = TabsToSpaces;
        view.SourceFolding = Folding;
        view.SourceIndentationGuides = Guides;
        view.SourceMatchBrackets = MatchBrackets;
    }
}

public sealed record PresentationChoice( DocumentPresentation Paper, double Zoom );

public sealed record DocumentViewActions(
    Func<SourceViewChoice, Task<SourceViewChoice?>> Source,
    Func<DocumentPresentation, double, Task<PresentationChoice?>> Presentation,
    Action CaptureReading,
    Func<Task> Refresh,
    Action<string> Notify,
    Action<BookSide, string, bool> Wrap,
    Func<EditorView, Task> SelectEditor );

/// <summary>Preferences belong to the book and resource that opened the dialog, even if the host reuses the same window.</summary>
public sealed class DocumentViewCommands( Func<DocumentSurfacesSession?> current, Func<bool> pdfFocused, Func<BookSide, string, bool> hasEditor,
    Func<string, string> text )
{
    private const string WordWrap = "source-word-wrap";
    private const string Source = "source-view-preferences";
    private const string Document = "document-view-preferences";
    private const string Reset = "reset-document-view";
    private const string Code = "view-code";
    private const string Split = "view-split";
    private const string Design = "view-design";

    public static ImmutableArray<ViewEntry> Wrap { get; } = [
        ( WordWrap, "SourceWordWrapCommand", "align-left" )
    ];

    public static ImmutableArray<ViewEntry> Preferences { get; } = [
        ( Source, "CodeAndSplitPreferences2", "settings" ),
        ( Document, "DocumentViewPreferences2", "settings" )
    ];

    public static ImmutableArray<( string Id, string TitleKey )> Defaults { get; } = [
        ( Reset, "ResetDocumentPaperAndZoom" )
    ];

    public static ImmutableArray<ViewEntry> Editors { get; } = [
        ( Code, "CodeViewHTMLXMLCSS", "code" ),
        ( Split, "SplitViewCodeAndDesign", "split" ),
        ( Design, "DesignView", "design" )
    ];

    /// <summary>The editor a pane selects for one of the registered mode commands.</summary>
    public static EditorView EditorFor( string id ) => id switch
    {
        Code => EditorView.Code,
        Split => EditorView.Split,
        Design => EditorView.Design,
        _ => throw new ArgumentOutOfRangeException( nameof( id ) )
    };

    public void Register<T>( CommandRegistry<T> router, DocumentViewActions actions ) where T : ICommandDeclaration
    {
        router.Register( Code, () => actions.SelectEditor( EditorView.Code ), () => EditorUnavailable( false ) );
        router.Register( Split, () => actions.SelectEditor( EditorView.Split ), () => EditorUnavailable( true ) );
        router.Register( Design, () => actions.SelectEditor( EditorView.Design ), () => EditorUnavailable( true ) );
        router.Register( WordWrap, () => ToggleWrap( actions ), () => SourceUnavailable( true ) );
        router.Register( Source, () => EditAsync( Source, actions ), () => SourceUnavailable( false ) );
        router.Register( Document, () => EditAsync( Document, actions ), PresentationUnavailable );
        router.Register( Reset, () => EditAsync( Reset, actions ), PresentationUnavailable );
    }

    private EditingSession? Active => pdfFocused() ? null : current()?.Editing;

    private string? EditorUnavailable( bool needsHtml )
    {
        if ( pdfFocused() )
            return text( "SelectAnEPUBSourceToChangeItsEditorOr" );
        if ( current()?.Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        var state = session.Workspace;
        var book = session.BookFor( state.ActiveSide );
        if ( needsHtml )
            return book?.FindDocument( state.ActivePath ) is null ? text( "SelectAnHTMLXHTMLBookDocumentFirst" ) : null;
        return book is null || state.ActivePath is null ? text( "SelectABookSourceFirst" ) : null;
    }

    private string? SourceUnavailable( bool wrap )
    {
        if ( Active is { Workspace: { ActivePath: { } path } state } session && session.BookFor( state.ActiveSide ) is { } book &&
            ( wrap ? state.Editor is EditorView.Code or EditorView.Split && hasEditor( state.ActiveSide, path ) : WorkspaceState.IsTextResource( book, path ) ) )
            return null;
        return text( "SelectATextualBookResourceFirst" );
    }

    private string? PresentationUnavailable() =>
        Active is { Workspace: { } state } session && session.BookFor( state.ActiveSide )?.FindDocument( state.ActivePath ) is not null
            ? null : text( "SelectAnHTMLXHTMLBookSourceFirst" );

    private void ToggleWrap( DocumentViewActions actions )
    {
        if ( Active?.Workspace is not { ActivePath: { } path } state )
            return;
        var view = state.ViewFor( state.ActiveSide, path );
        view.SourceWordWrap = !view.SourceWordWrap;
        actions.Wrap( state.ActiveSide, path, view.SourceWordWrap );
    }

    private async Task EditAsync( string id, DocumentViewActions actions )
    {
        if ( Active is not { Workspace: { ActivePath: { } path } state } session || session.BookFor( state.ActiveSide ) is not { } book )
            return;
        var side = state.ActiveSide;
        var view = state.ViewFor( side, path );
        if ( id == Source )
        {
            var source = await actions.Source( SourceViewChoice.Read( view, state.StackedSplits.GetValueOrDefault( side ) ) );
            if ( source is null || !Current() )
                return;
            actions.CaptureReading();
            source.Apply( view );
            state.StackedSplits[ side ] = source.Stacked;
        }
        else
        {
            var choice = id == Reset ? new PresentationChoice( new(), DocumentViewState.DefaultZoom )
                : await actions.Presentation( DocumentPresentation.Normalize( state.PresentationFor( side ) ), view.Zoom );
            if ( choice is null || !Current() )
                return;
            actions.CaptureReading();
            state.Presentations[ side ] = DocumentPresentation.Normalize( choice.Paper );
            foreach ( var resource in book.GetResourceCatalog().Where( resource => resource.IsText ) )
            {
                state.ViewFor( side, resource.Path ).Zoom = DocumentViewState.NormalizeZoom( choice.Zoom );
            }
        }

        await actions.Refresh();
        if ( Current() )
        {
            actions.Notify( id switch
            {
                Source => text( "CodeAndSplitViewPreferencesUpdated" ),
                Reset => text( "DocumentPaperAndZoomReset" ),
                _ => text( "DocumentViewPreferencesUpdatedEPUBContentUnchanged" )
            } );
        }
        return;

        bool Current() => ReferenceEquals( session, Active ) && ReferenceEquals( state, session.Workspace ) &&
            ReferenceEquals( book, session.BookFor( side ) ) && state.ActiveSide == side && state.ActivePath == path;
    }
}
