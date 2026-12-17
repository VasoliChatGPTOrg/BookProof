using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

internal sealed partial class DocumentSurfacesSuite : BookFixtureSuite
{
    private const BookSide Side = BookSide.Revision;
    private static readonly DocumentLocation First = new( Side, "first.xhtml" );
    private static readonly DocumentLocation Second = new( Side, "second.xhtml" );
    private static readonly DocumentLocation Third = new( Side, "third.xhtml" );

    // #652 and #655. Scope and zoom use separate sessions with the same two-chapter spine.
    private static async Task<EditingSession> TwoChapterSession()
    {
        var session = new EditingSession();
        session.SetBook( Side, await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ) ) );
        return session;
    }

    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new DocumentSurfacesModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await TextDirectionChecks();
        await InkHitTesting();

        // #654 and #650. A deferred paragraph must see current highlights without reopening the document.
        await Test( "Design spans follow annotation changes across blocks and disappear when hidden or removed",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>First</p><p>Next</p></body></html>";
                var start = source.IndexOf( "irst", StringComparison.Ordinal );
                var end = source.IndexOf( "Next", StringComparison.Ordinal ) + 2;
                var mark = ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", Side, First.Path, source, start, end, null, null );
                EditingSession session = new();
                using var document = new RenderedDesignDocument( new( Side, First.Path, source, false ), null );
                session.ChangeAnnotations( session.Workspace.Annotations, [ mark ] );
                var spans = document.AnnotationSpans( session );
                Check( spans is [ { BlockIndex: 0, Start: 1, End: 5 }, { BlockIndex: 1, Start: 0, End: 2 } ] );
                Check( document.AnnotationSpans( session ) == spans );
                var edited = mark with
                {
                    Color = "blue"
                };
                session.ChangeAnnotations( session.Workspace.Annotations, [ edited ] );
                Check( document.AnnotationSpans( session ) is [ { Annotation.Color: "blue" }, _ ] );
                session.Workspace.AnnotationDisplay = new( Shown: false );
                Check( document.AnnotationSpans( session ).IsEmpty );
                session.Workspace.AnnotationDisplay = new();
                Check( document.AnnotationSpans( session ).Length == 2 );
                session.ChangeAnnotations( session.Workspace.Annotations, [] );
                Check( document.AnnotationSpans( session ).IsEmpty );
                return Task.CompletedTask;
            } );

        // #654 and #650. Keep CoreSuite.Fonts discovery coverage with the display module.
        await Test( "Declared font families collect local sources across stylesheets and inline rules",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation );
                book.Resources[ "fonts/proof.woff2" ] = [ .. "wOF2"u8.ToArray() ];
                book.Resources[ "fonts/proof.ttf" ] = [ 0, 1, 0, 0 ];
                book.Resources[ "styles/book.css" ] = [ .. "@font-face { font-family: 'Proof Face'; src: url(\"../fonts/proof.woff2\") format('woff2') } @media screen { @font-face { font-family: Remote Face; src: url(https://example.com/r.woff) } }"u8 ];
                await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><style>@font-face { font-family: \"Inline Face\"; src: url(missing.ttf) } @font-face { font-family: 'proof face'; font-weight: bold; src: url(missing.ttf), url(fonts/proof.ttf) }</style></head><body><p>A</p></body></html>" );
                var fonts = BookFontDiscovery.Declared( book );
                var declared = fonts.Select( font => ( font.Family, string.Join( "|", font.Resources ) ) ).ToArray();
                Check( declared.SequenceEqual( new[]
                    {
                        ( "Inline Face", "" ), ( "Proof Face", "fonts/proof.woff2|fonts/proof.ttf" ), ( "Remote Face", "" )
                    } ),
                    "The declared book fonts were wrong: " + string.Join( "; ", declared ) );
            } );

        // #654 and #667. Preserve the ReviewSuite marker offsets and absence of synthetic pages.
        await Test( "Printed page breaks come only from the book's markers and stand at the text before them in their block",
            () =>
            {
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Pages</title></head><body>";
                using var marked = new DesignDocument( head
                                                       + "<p>First <em>page</em><span epub:type='pagebreak' title='12'>12</span> continues.</p><span role='doc-pagebreak' aria-label='xiii'></span><p>Next page.</p></body></html>" );
                var breaks = PrintedPageBreaks.Of( marked );
                Check( breaks.SequenceEqual( [ new PrintedBreak( 0, "First page".Length, "12" ), new PrintedBreak( 1, 0, "xiii" ) ] ),
                    "Printed page markers were not placed at their text offsets: " + string.Join( ", ", breaks ) );
                using var unmarked = new DesignDocument( head + "<p>One long paragraph.</p><p>Another paragraph.</p></body></html>" );
                Check( PrintedPageBreaks.Of( unmarked ).Count == 0, "A book without page markers received invented page breaks" );
                return Task.CompletedTask;
            } );

        // #581 and #656. A packaged document surface supplies both demo sides without an application resource loader.
        await Test( "The sample book keeps the original and revised source distinct",
            () =>
        {
            var sample = DocumentPreview.Sample;
            Check( !string.IsNullOrWhiteSpace( sample.Title ) && !sample.Excerpts.IsDefaultOrEmpty );
            Check( sample.OriginalSnippet != sample.RevisionSnippet );
            Check( sample.Source( true ) != sample.Source( false ) );
            return Task.CompletedTask;
        } );

        // #655, #656 and TD-67. Reflow must not move the synchronized caret. A split can retain distinct chapters.
        await Test( "Reading resumes across chapters without overwriting the independent source viewport",
            async () =>
            {
                var book = await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ) );
                var state = new WorkspaceState
                {
                    Mode = WorkMode.Edit,
                    Scope = BookViewScope.EntireEpub
                };
                ReadingPosition source = new( First, 0.25 );
                ReadingPosition page = new( Second, 0.5 );
                Check( DocumentViewport.Store( state, page, EditorView.Design, true ) );
                Check( !DocumentViewport.Store( state, new( Second, 0.5000001 ), EditorView.Design, true ) );
                Check( !DocumentViewport.Store( state, source, EditorView.Code, false ) );
                Check( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Code, true ) == source );
                Check( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Code )?.Location == Second );
                state.ViewFor( Side, First.Path ).Position = First;
                state.Scope = BookViewScope.CurrentHtml;
                Check( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Design )?.Location == First );
                state.Scope = BookViewScope.EntireEpub;
                state.ReadingResources[ Side ] = Third.Path;
                Check( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Design )?.Location == First );
            } );

        // #655 and #656. Only a synchronized pane may follow a visible chapter when leaving continuous reading.
        await Test( "Switching to one chapter preserves the active pane and ignores stale reading anchors",
            async () =>
        {
            var session = await TwoChapterSession();
            var state = session.Workspace;
            var reading = new Dictionary<BookSide, bool>();
            state.ActiveSide = Side;
            DocumentViewport.RememberDocument( state, Side, First.Path );
            state.ReadingResources[ Side ] = Second.Path;
            DocumentViewport.ChangeScope( session, BookViewScope.CurrentHtml, reading );
            Check( state.ActivePath == First.Path );

            reading[ Side ] = true;
            DocumentViewport.ChangeScope( session, BookViewScope.EntireEpub, reading );
            Check( state.ActivePath == First.Path );
            DocumentViewport.ChangeScope( session, BookViewScope.CurrentHtml, reading );
            Check( state.Scope == BookViewScope.CurrentHtml && state.ActivePath == Second.Path );
            Check( state.ActiveResources[ Side ] == Second.Path );

            state.ReadingResources[ Side ] = Third.Path;
            DocumentViewport.ChangeScope( session, BookViewScope.CurrentHtml, reading );
            Check( state.ActivePath == Second.Path );
            Check( !DocumentViewport.RememberDocument( state, BookSide.Original, First.Path ) );
            Check( state.ActiveResources[ BookSide.Original ] == First.Path && state.ActivePath == Second.Path );
        } );

        // #646, #652 and #655. The surface owns fit width even when no reader preferences are installed.
        await Test( "Fit width follows the current pane and refuses an unavailable presentation",
            async () =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            var state = new WorkspaceState();
            var first = state.PresentationFor( BookSide.Original );
            var second = state.PresentationFor( Side );
            first.FitToPane = second.FitToPane = false;
            var active = first;
            var reflows = 0;
            var available = false;
            var commands = host.GetServices<IPresentationCommands>().Single();
            commands.Register( router,
                new( () => active, () => available ? null : "closed",
                    () =>
                {
                    reflows ++;
                    return Task.CompletedTask;
                },
                    ( _, _ ) => throw new InvalidOperationException() ) );
            const string fit = "reading-fit-width";
            Check( !router.HasHandler( "reading-settings" ) && router.ContentChangeCommands.Contains( fit ) );
            Check( await router.ExecuteAsync( fit ) == "closed" && !first.FitToPane && reflows == 0 );
            available = true;
            active = second;
            Check( await router.ExecuteAsync( fit ) is null && second.FitToPane && !first.FitToPane && reflows == 1 );
        } );

        // #652: zoom in a book and zoom in a uniform comparison have different owners even for the same path.
        await Test( "Book zoom applies across chapters and preserves independent values in uniform comparison",
            async () =>
        {
            var session = await TwoChapterSession();
            var state = session.Workspace;
            BookZoom.Apply( session, Side, 1.5, false );
            Check( state.ViewFor( Side, First.Path ).Zoom == 1.5 && state.ViewFor( Side, Second.Path ).Zoom == 1.5 );
            BookZoom.Apply( session, Side, double.MaxValue, true );
            Check( state.UniformComparison.Zoom == DocumentViewState.MaximumZoom );
            Check( state.ViewFor( Side, First.Path ).Zoom == 1.5 && !session.CanUndo );
        } );

        // #656. Repeated paragraphs are ambiguous, so only unique reciprocal matches may align the two Design views.
        await Test( "Uniform comparison aligns unique blocks and skips repeated paragraphs",
            async () =>
        {
            const string chapter = "<p>Unique opening</p><p>Repeated</p><p>Repeated</p><p>Unique ending</p>";
            var ( _, _, comparison ) = await ComparedChapters( chapter, chapter );
            var pairs = ReadingBlockMatches.Find( comparison );
            Check( pairs.Count == 2 );
            Check( pairs.All( pair => pair.Original.Start == pair.Revision.Start ) );
            Check( pairs[ 0 ].Original.Start < pairs[ 1 ].Original.Start );
        } );

        // #646 and #619. The editor follows the active document. A delayed answer cannot update a different path on the same side.
        await WithTabs( "Document view choices reject a changed path and preserve the PDF refusal for all editors",
            async ( view, state ) =>
        {
            state.ActivePath = First.Path;
            state.Editor = EditorView.Code;
            var pdf = false;
            var captured = 0;
            var wrapped = false;
            var moved = true;
            var editor = EditorView.Code;
            List<string> messages = [];
            DocumentViewCommands commands = new( () => view, () => pdf, ( side, path ) => side == Side && path == First.Path, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            commands.Register( router, new( Source, Paper, () => captured ++, () => Task.CompletedTask, messages.Add,
                ( _, _, wrap ) => wrapped = wrap, Select ) );
            var first = state.ViewFor( Side, First.Path );
            var zoom = first.Zoom;
            var size = first.SourceFontSize;
            var stacked = state.StackedSplits.GetValueOrDefault( Side );
            Check( await router.ExecuteAsync( "source-view-preferences" ) is null && state.ActivePath == Second.Path );
            Check( first.SourceFontSize == size && state.StackedSplits.GetValueOrDefault( Side ) == stacked );
            state.ActivePath = First.Path;
            Check( await router.ExecuteAsync( "document-view-preferences" ) is null && state.ActivePath == Second.Path );
            Check( first.Zoom == zoom && captured == 0 && messages.Count == 0 );
            state.ActivePath = First.Path;
            moved = false;
            Check( await router.ExecuteAsync( "source-word-wrap" ) is null && wrapped && first.SourceWordWrap );
            Check( await router.ExecuteAsync( "source-view-preferences" ) is null && first is { SourceFontSize: 18, SourceWordWrap: true } );
            Check( state.StackedSplits[ Side ] != stacked && messages.Single() == "sr CodeAndSplitViewPreferencesUpdated" );
            Check( await router.ExecuteAsync( "document-view-preferences" ) is null && first.Zoom == 1.5 );
            Check( state.ViewFor( Side, Second.Path ).Zoom == 1.5 && messages.Last() == "sr DocumentViewPreferencesUpdatedEPUBContentUnchanged" );
            Check( await router.ExecuteAsync( "reset-document-view" ) is null && first.Zoom == DocumentViewState.DefaultZoom );
            Check( captured == 3 && messages.Last() == "sr DocumentPaperAndZoomReset" );
            foreach ( var ( id, kind ) in new[]
            {
                ( "view-split", EditorView.Split ), ( "view-design", EditorView.Design ), ( "view-code", EditorView.Code )
            } )
            {
                // #654: pane toggles must point to the same editor the router actually selects.
                Check( DocumentViewCommands.EditorFor( id ) == kind );
                Check( await router.ExecuteAsync( id ) is null && editor == kind );
            }
            pdf = true;
            Check( DocumentViewCommands.Editors.All( row => router.Unavailable( row.Id ) == "sr SelectAnEPUBSourceToChangeItsEditorOr" ) );
            Check( !router.HasHandler( "view-code-extra" ) && await router.ExecuteAsync( "source-word-wrap" ) == "sr SelectATextualBookResourceFirst" );
            Check( await router.ExecuteAsync( "reset-document-view" ) == "sr SelectAnHTMLXHTMLBookSourceFirst" && captured == 3 );
            return;

            Task<SourceViewChoice?> Source( SourceViewChoice initial )
            {
                if ( moved )
                {
                    state.ActivePath = Second.Path;
                }
                return Task.FromResult<SourceViewChoice?>( initial with
                {
                    FontSize = 18,
                    Stacked = !initial.Stacked
                } );
            }

            Task<PresentationChoice?> Paper( DocumentPresentation paper, double _ )
            {
                if ( moved )
                {
                    state.ActivePath = Second.Path;
                }
                return Task.FromResult<PresentationChoice?>( new( paper, 1.5 ) );
            }

            Task Select( EditorView selected )
            {
                editor = selected;
                return Task.CompletedTask;
            }
        } );

        // #646 and TD-84. Changing layout requires an EPUB host. Toggling visible marks must not rebuild the editor.
        await WithTabs( "Flow and page markers use the active book while guides repaint without changing scope or flow",
            async ( view, state ) =>
        {
            state.ActivePath = First.Path;
            state.Editor = EditorView.Code;
            var pdf = false;
            var design = false;
            var refreshes = 0;
            var repaints = 0;
            List<string> messages = [];
            DocumentFlowCommands commands = new( () => view, () => pdf, () => design, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            commands.Register( router, new( Refresh, SelectScope, () => repaints ++, () => repaints ++, messages.Add ) );
            Check( await router.ExecuteAsync( "pages" ) == "sr PagesAreAvailableInDesignOrSplitViewCode" );
            Check( await router.ExecuteAsync( "ruler" ) == "sr TheRulerIsAvailableInDesignOrSplit" );
            Check( await router.ExecuteAsync( "show-blocks" ) == "sr BlockBoundariesRequireDesign" );
            Check( await router.ExecuteAsync( "show-formatting" ) == "sr DirectFormattingRequiresDesign" );
            Check( await router.ExecuteAsync( "show-ocr-diffs" ) == "sr OcrDifferencesRequireCompare" );
            Check( repaints == 0 && refreshes == 0 );
            Check( await router.ExecuteAsync( "continuous" ) is null && state.Flow == DocumentFlow.Continuous );
            foreach ( var ( id, display ) in DocumentFlowCommands.Breaks )
            {
                Check( await router.ExecuteAsync( id ) is null && state.PageBreaks == display );
            }
            Check( refreshes == 4 && !router.HasHandler( "page-breaks-other" ) );
            state.Editor = EditorView.Split;
            design = true;
            var ruler = state.ShowRuler;
            Check( await router.ExecuteAsync( "ruler" ) is null && state.ShowRuler != ruler );
            Check( await router.ExecuteAsync( "pages" ) is null && state.Flow == DocumentFlow.Pages );
            Check( await router.ExecuteAsync( "formatting-marks" ) is null && state.ShowFormattingMarks );
            Check( await router.ExecuteAsync( "whitespace" ) is null && state.ShowWhitespace );
            Check( await router.ExecuteAsync( "show-blocks" ) is null && state.ShowBlockBoundaries );
            Check( refreshes == 6 && repaints == 3 && messages is [ "sr FormattingMarksShown", "sr WhitespaceShown" ] );
            Check( await router.ExecuteAsync( "current-html" ) is null && state.Scope == BookViewScope.CurrentHtml );
            Check( await router.ExecuteAsync( "entire-epub" ) is null && state.Scope == BookViewScope.EntireEpub );
            state.Mode = WorkMode.Compare;
            Check( await router.ExecuteAsync( "current-html" ) == "sr CompareReadsWholeBooks" && state.Scope == BookViewScope.EntireEpub );
            var differenceMarks = state.ShowOcrDifferences;
            Check( await router.ExecuteAsync( "show-ocr-diffs" ) is null && state.ShowOcrDifferences != differenceMarks );
            pdf = true;
            Check( DocumentFlowCommands.Layout.All( command => router.Unavailable( command.Id ) is not null ) );
            Check( await router.ExecuteAsync( "current-html" ) == "sr SelectAnEPUBSourceToChangeItsEditorOr" );
            Check( refreshes == 7 && repaints == 3 );
            return;

            Task Refresh()
            {
                refreshes ++;
                return Task.CompletedTask;
            }

            Task SelectScope( BookViewScope requested )
            {
                state.Scope = requested;
                return Task.CompletedTask;
            }
        } );

        // #619 (8d5b1e7c). Design may keep a stale selected tab. Compare displays book sides instead of document locations.
        await WithTabs( "Adjacent tabs wrap from the active document and fall back to the selected book in Compare",
            ( view, state ) =>
        {
            DocumentLocation?[] tabs = [ First, Second, Third ];
            state.ActivePath = Third.Path;
            Check( view.Adjacent( tabs, 0, 1 ) == 0 );
            Check( view.Adjacent( tabs, 0, - 1 ) == 1 );
            state.ActivePath = First.Path;
            Check( view.Adjacent( tabs, 2, - 1 ) == 2 );
            state.Mode = WorkMode.Compare;
            Check( view.Adjacent( [ null, null ], 1, 1 ) == 0 );
            Check( view.Adjacent( [ null ], 0, 1 ) is null );
            Check( !view.CanMove( First, 1 ) );
            return Task.CompletedTask;
        } );

        // ce1b8628 and #646. A book whose strip was never shown can be reordered independently.
        await WithTabs( "The first move initializes an unseen strip without reopening an explicitly empty one",
            ( view, state ) =>
        {
            state.OpenDocuments.Remove( Side );
            state.ActivePath = null;
            Check( !view.CanMove( Second, - 1 ) && !state.OpenDocuments.ContainsKey( Side ) );
            state.Mode = WorkMode.Compare;
            Check( view.Reorder( Second, 0, false, () => Check( state.OpenDocuments[ Side ].Count == 3 ) ) == 0 );
            Check( state.OpenDocuments[ Side ].SequenceEqual( [ Second.Path, First.Path, Third.Path ] ) );
            state.OpenDocuments[ Side ].Clear();
            Check( view.Reorder( Second, 0, false, () => Check( false ) ) is null );
            Check( state.OpenDocuments[ Side ].Count == 0 );
            return Task.CompletedTask;
        } );

        // #577 and #584. Keep pin order when moving by keyboard or dropping on an absolute position.
        await WithTabs( "A reordered tab stays in the unpinned part of the strip",
            ( view, state ) =>
        {
            state.PinnedDocuments[ Side ] = [ First.Path ];
            var captures = 0;
            Check( view.Reorder( First, 1, true, Capture ) is null );
            Check( view.Reorder( Third, 0, false, Capture ) is null );
            Check( view.Reorder( Second, - 1, true, Capture ) is null );
            Check( captures == 0 && view.CanMove( Second, 1 ) );
            Check( view.Reorder( Second, 1, true, Capture ) == 2 );
            Check( state.OpenDocuments[ Side ].SequenceEqual( [ First.Path, Third.Path, Second.Path ] ) );
            Check( view.Reorder( Second, 1, false, Capture ) == 1 && captures == 2 );
            Check( state.PinnedDocuments[ Side ].Single() == First.Path );
            Check( view.Reorder( Third, 1, false, () => state.PinnedDocuments[ Side ].Add( Second.Path ) ) is null );
            Check( state.OpenDocuments[ Side ].SequenceEqual( [ First.Path, Second.Path, Third.Path ] ) );
            return Task.CompletedTask;
            void Capture() => captures ++;
        } );

        // #439 and #654. The four drawing modes are mutually exclusive, and every placement uses the same active ID.
        await Test( "Ink commands switch tools and restore text selection on the second activation",
            async () =>
        {
            List<string> status = [];
            var changes = 0;
            DesignInkController input = new( () => throw new InvalidOperationException(), () => changes ++, status.Add );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            new InkCommands( input ).Register( router, () => null );
            foreach ( var entry in InkCommands.Definitions )
            {
                Check( await router.ExecuteAsync( entry.Id ) is null && InkCommands.Active( input.ActiveInkMode ) == entry.Id );
            }
            Check( await router.ExecuteAsync( "ink-eraser" ) is null && input.ActiveInkMode is null );
            Check( changes == 5 && status.Count == 5 );
        } );

        // #579, #583 and #654. Floating replaces the second view. Redocking restores the same document without editing it.
        await WithTabs( "Split and floating commands share a book tab and leave PDF focus alone",
            async ( view, state ) =>
        {
            state.ActivePath = First.Path;
            var pdf = true;
            var captured = 0;
            var closed = 0;
            List<DocumentLocation> activated = [];
            List<string> messages = [];
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            DocumentPaneCommands panes = new( () => view,
                () => pdf,
                () => captured ++,
                () => closed ++,
                ( side, path ) => activated.Add( new( side, path ) ),
                () => Task.CompletedTask,
                messages.Add );
            panes.Register( router );
            Check( DocumentPaneCommands.Definitions.All( entry => router.HasHandler( entry.Id ) ) );
            Check( await router.ExecuteAsync( "split-document-right" ) is not null && captured == 0 );
            pdf = false;
            Check( await router.ExecuteAsync( "split-document-down" ) is null );
            Check( state.SplitOf( Side, First.Path )?.Orientation == DocumentSplitOrientation.Down );
            Check( await router.ExecuteAsync( "float-document" ) is null && captured == 2 );
            Check( state.SplitOf( Side, First.Path ) is null && state.FloatingDocument?.Path == First.Path );
            Check( await router.ExecuteAsync( DocumentPaneCommands.Close ) is not null );
            Check( await router.ExecuteAsync( DocumentPaneCommands.Redock ) is null && closed == 1 );
            Check( state.FloatingDocument is null && activated.Single() == First && messages.Count == 3 );
        } );

        // #646, #632 and #604. Only the six stable IDs route. A PDF has no document to pin or close.
        await WithTabs( "The shared router dispatches document actions only to the current view",
            async ( view, state ) =>
        {
            var count = 1;
            var pdf = false;
            DocumentTabCommands commands = new( () => view, () => count, () => pdf, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<int> directions = [];
            List<DocumentLocation> closed = [];
            List<DocumentLocation> pinned = [];
            commands.Register( router, Select, Move, tab => Record( closed, tab ), tab => Record( pinned, tab ) );
            foreach ( var entry in DocumentTabCommands.Navigation.Concat( DocumentTabCommands.Pinning ) )
            {
                Check( router.HasHandler( entry.Id ) && !router.HasHandler( entry.Id + "-unknown" ) );
            }
            Check( await router.ExecuteAsync( "next-document-tab" ) == "sr OpenAnotherDocumentToSwitchTabs" );
            count = 3;
            Check( await router.ExecuteAsync( "previous-document-tab" ) is null && directions is [ - 1 ] );
            Check( await router.ExecuteAsync( "next-document-tab" ) is null && directions is [ - 1, 1 ] );
            state.ActivePath = Second.Path;
            Check( await router.ExecuteAsync( "move-tab-left" ) is null );
            Check( await router.ExecuteAsync( "move-tab-right" ) is null );
            Check( directions is [ - 1, 1, - 1, 1 ] );
            state.PinnedDocuments[ Side ] = [ First.Path ];
            Check( await router.ExecuteAsync( "move-tab-left" ) == "sr MoveOnlyBetweenUnpinnedTabs" && directions.Count == 4 );
            pdf = true;
            Check( await router.ExecuteAsync( "pin-document-tab" ) == "sr SelectAnOpenBookDocumentToReorder" );
            Check( await router.ExecuteAsync( "close-document" ) == "sr SelectAnOpenBookDocumentToClose" );
            pdf = false;
            Check( await router.ExecuteAsync( "pin-document-tab" ) is null && pinned.Single() == Second );
            state.ActivePath = Third.Path;
            Check( await router.ExecuteAsync( "close-document" ) is null && closed.Single() == Third );
            view.Dispose();
            Check( router.Unavailable( "next-document-tab" ) == "sr WorkspaceNotIncluded" );
            Check( view.Reorder( Second, 1, true, () => Check( false ) ) is null );
            return;

            Task Select( int direction )
            {
                directions.Add( direction );
                return Task.CompletedTask;
            }

            Task Move( DocumentLocation location, int direction )
            {
                Check( location == Second );
                return Select( direction );
            }

            static Task Record( List<DocumentLocation> targets, DocumentLocation tab )
            {
                targets.Add( tab );
                return Task.CompletedTask;
            }
        } );
        return Complete();

        Task WithTabs( string name, Func<DocumentSurfacesSession, WorkspaceState, Task> verify ) => Test( name,
            async () =>
        {
            var book = await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ), ( Third.Path, "<p>C</p>" ) );
            var session = new EditingSession();
            session.SetBook( Side, book );
            session.Workspace.Mode = WorkMode.Edit;
            session.Workspace.OpenDocumentPathsFor( Side, book );
            using var scope = new SessionScope<EditingSession>( factory, session );
            await verify( scope.Find<DocumentSurfacesSession>()!, session.Workspace );
            Check( session is { CanUndo: false, Buffers.Count: 0 } );
        } );
    }
}
