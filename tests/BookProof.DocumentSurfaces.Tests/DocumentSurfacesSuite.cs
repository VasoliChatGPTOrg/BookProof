using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite() : ModuleBookFixture<ServiceProvider>( () => ModuleComposition.Build( new ServiceCollection(), [ new DocumentSurfacesModule() ] ) )
{
    private IServiceScopeFactory Factory => Services.GetRequiredService<IServiceScopeFactory>();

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

    // #654 and #650. A deferred paragraph must see current highlights without reopening the document.
    [ Fact( DisplayName = "Design spans follow annotation changes across blocks and disappear when hidden or removed" ) ]
    public void ShowsAnnotationSpans()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>First</p><p>Next</p></body></html>";
        var start = source.IndexOf( "irst", StringComparison.Ordinal );
        var end = source.IndexOf( "Next", StringComparison.Ordinal ) + 2;
        var mark = ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", Side, First.Path, source, start, end, null, null );
        EditingSession session = new();
        using var document = new RenderedDesignDocument( new( Side, First.Path, source, false ), null );
        session.ChangeAnnotations( session.Workspace.Annotations, [ mark ] );
        var spans = document.AnnotationSpans( session );
        Assert.True( spans is [ { BlockIndex: 0, Start: 1, End: 5 }, { BlockIndex: 1, Start: 0, End: 2 } ] );
        Assert.True( document.AnnotationSpans( session ) == spans );
        var edited = mark with
        {
            Color = "blue"
        };
        session.ChangeAnnotations( session.Workspace.Annotations, [ edited ] );
        Assert.True( document.AnnotationSpans( session ) is [ { Annotation.Color: "blue" }, _ ] );
        session.Workspace.AnnotationDisplay = new( Shown: false );
        Assert.True( document.AnnotationSpans( session ).IsEmpty );
        session.Workspace.AnnotationDisplay = new();
        Assert.Equal( 2, document.AnnotationSpans( session ).Length );
        session.ChangeAnnotations( session.Workspace.Annotations, [] );
        Assert.True( document.AnnotationSpans( session ).IsEmpty );
    }

    // #654 and #650. Keep CoreSuite.Fonts discovery coverage with the display module.
    [ Fact( DisplayName = "Declared font families collect local sources across stylesheets and inline rules" ) ]
    public async Task ResolvesLocalFonts()
    {
        var book = await ContentsBook( ContentsNavigation );
        book.Resources[ "fonts/proof.woff2" ] = [ .. "wOF2"u8.ToArray() ];
        book.Resources[ "fonts/proof.ttf" ] = [ 0, 1, 0, 0 ];
        book.Resources[ "styles/book.css" ] = [ .. "@font-face { font-family: 'Proof Face'; src: url(\"../fonts/proof.woff2\") format('woff2') } @media screen { @font-face { font-family: Remote Face; src: url(https://example.com/r.woff) } }"u8 ];
        await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><style>@font-face { font-family: \"Inline Face\"; src: url(missing.ttf) } @font-face { font-family: 'proof face'; font-weight: bold; src: url(missing.ttf), url(fonts/proof.ttf) }</style></head><body><p>A</p></body></html>", ct: TestContext.Current.CancellationToken );
        var fonts = BookFontDiscovery.Declared( book, cancellationToken: TestContext.Current.CancellationToken );
        var declared = fonts.Select( font => ( font.Family, string.Join( "|", font.Resources ) ) ).ToArray();
        Assert.True( declared.SequenceEqual( new[]
        {
            ( "Inline Face", "" ), ( "Proof Face", "fonts/proof.woff2|fonts/proof.ttf" ), ( "Remote Face", "" )
        } ), "The declared book fonts were wrong: " + string.Join( "; ", declared ) );
    }

    // #438 ("Re-anchor after reflow/document edits with ambiguous resolution"). A mark is found in the draft, but a Design page knew its blocks only by their
    // place in the text that was opened, so typing earlier in the chapter moved every later mark by the length of what was typed.
    [ Fact( DisplayName = "Design spans stay on their words when text is typed or deleted before them" ) ]
    public void AnnotationSpansFollowTyping()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>First</p><p>Next words</p></body></html>";
        var start = source.IndexOf( "words", StringComparison.Ordinal );
        EditingSession session = new();
        session.ChangeAnnotations( session.Workspace.Annotations,
            [ ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", Side, First.Path, source, start, start + "words".Length, null, null ) ] );
        SourceBuffer buffer = new( Side, First.Path, source, false );
        using var document = new RenderedDesignDocument( buffer, null );
        Assert.True( document.AnnotationSpans( session ) is [ { BlockIndex: 1, Start: 5, End: 10 } ] );
        string[] typed = [ "First, and more text than before", "1", "First" ];
        foreach ( var text in typed )
        {
            document.Model.ReplaceEditingText( document.Model.Blocks[ 0 ], text );
            buffer.Update( document.Model.Source, false );
            document.AcceptRevision();
            Assert.True( document.AnnotationSpans( session ) is [ { BlockIndex: 1, Start: 5, End: 10 } ], $"The mark left its words after “{text}” was typed before them" );
        }
    }

    // #654 and #667. Preserve the ReviewSuite marker offsets and absence of synthetic pages.
    [ Fact( DisplayName = "Printed page breaks come only from the book's markers and stand at the text before them in their block" ) ]
    public void HonorsPrintedPageBreaks()
    {
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Pages</title></head><body>";
        using var marked = new DesignDocument( head + "<p>First <em>page</em><span epub:type='pagebreak' title='12'>12</span> continues.</p><span role='doc-pagebreak' aria-label='xiii'></span><p>Next page.</p></body></html>" );
        var breaks = PrintedPageBreaks.Of( marked );
        Assert.True( breaks.SequenceEqual( [ new PrintedBreak( 0, "First page".Length, "12" ), new PrintedBreak( 1, 0, "xiii" ) ] ), "Printed page markers were not placed at their text offsets: " + string.Join( ", ", breaks ) );
        using var unmarked = new DesignDocument( head + "<p>One long paragraph.</p><p>Another paragraph.</p></body></html>" );
        Assert.True( PrintedPageBreaks.Of( unmarked ).Count == 0, "A book without page markers received invented page breaks" );
    }

    // #581 and #656. A packaged document surface supplies both demo sides without an application resource loader.
    [ Fact( DisplayName = "The sample book keeps the original and revised source distinct" ) ]
    public void KeepsSampleSourcesDistinct()
    {
        var sample = DocumentPreview.Sample;
        Assert.True( !string.IsNullOrWhiteSpace( sample.Title ) && !sample.Excerpts.IsDefaultOrEmpty );
        Assert.True( sample.OriginalSnippet != sample.RevisionSnippet );
        Assert.True( sample.Source( true ) != sample.Source( false ) );
    }

    // #655, #656 and TD-67. Reflow must not move the synchronized caret. A split can retain distinct chapters.
    [ Fact( DisplayName = "Reading resumes across chapters without overwriting the independent source viewport" ) ]
    public async Task ResumesAcrossChapters()
    {
        var book = await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ) );
        var state = new WorkspaceState
        {
            Mode = WorkMode.Edit,
            Scope = BookViewScope.EntireEpub
        };
        ReadingPosition source = new( First, 0.25 );
        ReadingPosition page = new( Second, 0.5 );
        Assert.True( DocumentViewport.Store( state, page, EditorView.Design, true ) );
        Assert.False( DocumentViewport.Store( state, new( Second, 0.5000001 ), EditorView.Design, true ) );
        Assert.False( DocumentViewport.Store( state, source, EditorView.Code, false ) );
        Assert.True( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Code, true ) == source );
        Assert.True( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Code )?.Location == Second );
        state.ViewFor( Side, First.Path ).Position = First;
        state.Scope = BookViewScope.CurrentHtml;
        Assert.True( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Design )?.Location == First );
        state.Scope = BookViewScope.EntireEpub;
        state.ReadingResources[ Side ] = Third.Path;
        Assert.True( DocumentViewport.Restore( state, Side, book, First.Path, EditorView.Design )?.Location == First );
    }

    // #655 and #656. Only a synchronized pane may follow a visible chapter when leaving continuous reading.
    [ Fact( DisplayName = "Switching to one chapter preserves the active pane and ignores stale reading anchors" ) ]
    public async Task PreservesActivePane()
    {
        var session = await TwoChapterSession();
        var state = session.Workspace;
        var reading = new Dictionary<BookSide, bool>();
        state.ActiveSide = Side;
        DocumentViewport.RememberDocument( state, Side, First.Path );
        state.ReadingResources[ Side ] = Second.Path;
        DocumentViewport.ChangeScope( session, BookViewScope.CurrentHtml, reading );
        Assert.True( state.ActivePath == First.Path );
        reading[ Side ] = true;
        DocumentViewport.ChangeScope( session, BookViewScope.EntireEpub, reading );
        Assert.True( state.ActivePath == First.Path );
        DocumentViewport.ChangeScope( session, BookViewScope.CurrentHtml, reading );
        Assert.True( state.Scope == BookViewScope.CurrentHtml && state.ActivePath == Second.Path );
        Assert.True( state.ActiveResources[ Side ] == Second.Path );
        state.ReadingResources[ Side ] = Third.Path;
        DocumentViewport.ChangeScope( session, BookViewScope.CurrentHtml, reading );
        Assert.True( state.ActivePath == Second.Path );
        Assert.False( DocumentViewport.RememberDocument( state, BookSide.Original, First.Path ) );
        Assert.True( state.ActiveResources[ BookSide.Original ] == First.Path && state.ActivePath == Second.Path );
    }

    // #646, #652 and #655. The surface owns fit width even when no reader preferences are installed.
    [ Fact( DisplayName = "Fit width follows the current pane and refuses an unavailable presentation" ) ]
    public async Task FitsCurrentPane()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new DocumentSurfacesModule() ] );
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
            new( () => active, () => available ? null : "closed", () =>
        {
            reflows ++;
            return Task.CompletedTask;
        }, ( _, _ ) => throw new InvalidOperationException() ) );
        const string fit = "reading-fit-width";
        Assert.True( !router.HasHandler( "reading-settings" ) && router.ContentChangeCommands.Contains( fit ) );
        Assert.True( await router.ExecuteAsync( fit ) == "closed" && !first.FitToPane && reflows == 0 );
        available = true;
        active = second;
        Assert.True( await router.ExecuteAsync( fit ) is null && second.FitToPane && !first.FitToPane && reflows == 1 );
    }

    // #652: zoom in a book and zoom in a uniform comparison have different owners even for the same path.
    [ Fact( DisplayName = "Book zoom applies across chapters and preserves independent values in uniform comparison" ) ]
    public async Task PreservesBookZoom()
    {
        var session = await TwoChapterSession();
        var state = session.Workspace;
        BookZoom.Apply( session, Side, 1.5, false );
        Assert.True( state.ViewFor( Side, First.Path ).Zoom == 1.5 && state.ViewFor( Side, Second.Path ).Zoom == 1.5 );
        BookZoom.Apply( session, Side, double.MaxValue, true );
        Assert.True( state.UniformComparison.Zoom == DocumentViewState.MaximumZoom );
        Assert.True( state.ViewFor( Side, First.Path ).Zoom == 1.5 && !session.CanUndo );
    }

    // #656. Repeated paragraphs are ambiguous, so only unique reciprocal matches may align the two Design views.
    [ Fact( DisplayName = "Uniform comparison aligns unique blocks and skips repeated paragraphs" ) ]
    public async Task AlignsUniqueBlocks()
    {
        const string chapter = "<p>Unique opening</p><p>Repeated</p><p>Repeated</p><p>Unique ending</p>";
        var ( original, revision ) = await ChapterPair( chapter, chapter );
        var comparison = ComparisonEngine.Compare( original, revision, new(), TestContext.Current.CancellationToken );
        var pairs = ReadingBlockMatches.Find( comparison, ct: TestContext.Current.CancellationToken );
        Assert.Equal( 2, pairs.Count );
        Assert.True( pairs.All( pair => pair.Original.Start == pair.Revision.Start ) );
        Assert.True( pairs[ 0 ].Original.Start < pairs[ 1 ].Original.Start );
    }

    // #646 and #619. The editor follows the active document. A delayed answer cannot update a different path on the same side.
    [ Fact( DisplayName = "Document view choices reject a changed path and preserve the PDF refusal for all editors" ) ]
    public async Task RechecksDocumentPath()
    {
        await WithTabs( async ( view, state ) =>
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
            commands.Register( router, new( Source, Paper, () => captured ++, () => Task.CompletedTask, messages.Add, ( _, _, wrap ) => wrapped = wrap, Select ) );
            var first = state.ViewFor( Side, First.Path );
            var zoom = first.Zoom;
            var size = first.SourceFontSize;
            var stacked = state.StackedSplits.GetValueOrDefault( Side );
            Assert.True( await router.ExecuteAsync( "source-view-preferences" ) is null && state.ActivePath == Second.Path );
            Assert.True( first.SourceFontSize == size && state.StackedSplits.GetValueOrDefault( Side ) == stacked );
            state.ActivePath = First.Path;
            Assert.True( await router.ExecuteAsync( "document-view-preferences" ) is null && state.ActivePath == Second.Path );
            Assert.True( first.Zoom == zoom && captured == 0 && messages.Count == 0 );
            state.ActivePath = First.Path;
            moved = false;
            Assert.True( await router.ExecuteAsync( "source-word-wrap" ) is null && wrapped && first.SourceWordWrap );
            Assert.True( await router.ExecuteAsync( "source-view-preferences" ) is null && first is { SourceFontSize: 18, SourceWordWrap: true } );
            Assert.True( state.StackedSplits[ Side ] != stacked && messages.Single() == "sr CodeAndSplitViewPreferencesUpdated" );
            Assert.True( await router.ExecuteAsync( "document-view-preferences" ) is null && first.Zoom == 1.5 );
            Assert.True( state.ViewFor( Side, Second.Path ).Zoom == 1.5 && messages.Last() == "sr DocumentViewPreferencesUpdatedEPUBContentUnchanged" );
            Assert.True( await router.ExecuteAsync( "reset-document-view" ) is null && first.Zoom == DocumentViewState.DefaultZoom );
            Assert.True( captured == 3 && messages.Last() == "sr DocumentPaperAndZoomReset" );
            foreach ( var ( id, kind ) in new[]
            {
                ( "view-split", EditorView.Split ),
                ( "view-design", EditorView.Design ),
                ( "view-code", EditorView.Code )
            }

            )
            {
                // #654: pane toggles must point to the same editor the router actually selects.
                Assert.True( DocumentViewCommands.EditorFor( id ) == kind );
                Assert.True( await router.ExecuteAsync( id ) is null && editor == kind );
            }

            pdf = true;
            Assert.True( DocumentViewCommands.Editors.All( row => router.Unavailable( row.Id ) == "sr SelectAnEPUBSourceToChangeItsEditorOr" ) );
            Assert.True( !router.HasHandler( "view-code-extra" ) && await router.ExecuteAsync( "source-word-wrap" ) == "sr SelectATextualBookResourceFirst" );
            Assert.True( await router.ExecuteAsync( "reset-document-view" ) == "sr SelectAnHTMLXHTMLBookSourceFirst" && captured == 3 );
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
    }

    // #646 and TD-84. Changing layout requires an EPUB host. Toggling visible marks must not rebuild the editor.
    [ Fact( DisplayName = "Flow and page markers use the active book while guides repaint without changing scope or flow" ) ]
    public async Task UpdatesPageMarkers()
    {
        await WithTabs( async ( view, state ) =>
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
            Assert.Equal( "sr PagesAreAvailableInDesignOrSplitViewCode", await router.ExecuteAsync( "pages" ) );
            Assert.Equal( "sr TheRulerIsAvailableInDesignOrSplit", await router.ExecuteAsync( "ruler" ) );
            Assert.Equal( "sr BlockBoundariesRequireDesign", await router.ExecuteAsync( "show-blocks" ) );
            Assert.Equal( "sr DirectFormattingRequiresDesign", await router.ExecuteAsync( "show-formatting" ) );
            Assert.Equal( "sr OcrDifferencesRequireCompare", await router.ExecuteAsync( "show-ocr-diffs" ) );
            Assert.True( repaints == 0 && refreshes == 0 );
            Assert.True( await router.ExecuteAsync( "continuous" ) is null && state.Flow == DocumentFlow.Continuous );
            foreach ( var ( id, display ) in DocumentFlowCommands.Breaks )
            {
                Assert.True( await router.ExecuteAsync( id ) is null && state.PageBreaks == display );
            }

            Assert.True( refreshes == 4 && !router.HasHandler( "page-breaks-other" ) );
            // #757: the pages of a print stand in the place of the editors, so their ruler does not depend on the editor view.
            CommandRegistry<ICommandDeclaration> printing = new( () => null, () => [] );
            new DocumentFlowCommands( () => view, () => pdf, () => design, key => key, () => true ).Register( printing,
                new( Refresh, SelectScope, () => repaints ++, () => repaints ++, messages.Add ) );
            Assert.True( printing.Unavailable( "ruler" ) is null && printing.Unavailable( "pages" ) is not null );

            state.Editor = EditorView.Split;
            design = true;
            var ruler = state.ShowRuler;
            Assert.True( await router.ExecuteAsync( "ruler" ) is null && state.ShowRuler != ruler );
            Assert.True( await router.ExecuteAsync( "pages" ) is null && state.Flow == DocumentFlow.Pages );
            Assert.True( await router.ExecuteAsync( "formatting-marks" ) is null && state.ShowFormattingMarks );
            Assert.True( await router.ExecuteAsync( "whitespace" ) is null && state.ShowWhitespace );
            Assert.True( await router.ExecuteAsync( "show-blocks" ) is null && state.ShowBlockBoundaries );
            Assert.True( refreshes == 6 && repaints == 3 && messages is [ "sr FormattingMarksShown", "sr WhitespaceShown" ] );
            Assert.True( await router.ExecuteAsync( "current-html" ) is null && state.Scope == BookViewScope.CurrentHtml );
            Assert.True( await router.ExecuteAsync( "entire-epub" ) is null && state.Scope == BookViewScope.EntireEpub );
            state.Mode = WorkMode.Compare;
            Assert.True( await router.ExecuteAsync( "current-html" ) == "sr CompareReadsWholeBooks" && state.Scope == BookViewScope.EntireEpub );
            var differenceMarks = state.ShowOcrDifferences;
            Assert.True( await router.ExecuteAsync( "show-ocr-diffs" ) is null && state.ShowOcrDifferences != differenceMarks );
            pdf = true;
            Assert.True( DocumentFlowCommands.Layout.All( command => router.Unavailable( command.Id ) is not null ) );
            Assert.Equal( "sr SelectAnEPUBSourceToChangeItsEditorOr", await router.ExecuteAsync( "current-html" ) );
            Assert.True( refreshes == 7 && repaints == 3 );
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
    }

    // #239 (8891740c6) and #646. The ribbon switches the page markers as a whole; the style chosen in the menu does not come back.
    [ Fact( DisplayName = "Page markers are hidden in any style and shown again as the zigzag line" ) ]
    public Task TogglesPageMarkers() => WithTabs( async ( view, state ) =>
    {
        const string toggle = "toggle-page-markers";
        DocumentFlowCommands commands = new( () => view, () => false, () => true, key => key );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var refreshes = 0;
        commands.Register( router,
            new( () =>
        {
            refreshes ++;
            return Task.CompletedTask;
        },
                _ => throw new InvalidOperationException(),
                () => throw new InvalidOperationException(),
                () => throw new InvalidOperationException(),
                _ => throw new InvalidOperationException() ) );
        state.PageBreaks = PageBreakDisplay.Line;
        Assert.True( await router.ExecuteAsync( toggle ) is null && state.PageBreaks == PageBreakDisplay.Hidden );
        Assert.True( await router.ExecuteAsync( toggle ) is null && state.PageBreaks == PageBreakDisplay.Zigzag && refreshes == 2 );
    } );

    // #619 (8d5b1e7c). Design may keep a stale selected tab. Compare displays book sides instead of document locations.
    [ Fact( DisplayName = "Adjacent tabs wrap from the active document and fall back to the selected book in Compare" ) ]
    public async Task WrapsAdjacentTabs()
    {
        await WithTabs( ( view, state ) =>
        {
            DocumentLocation?[] tabs = [ First, Second, Third ];
            state.ActivePath = Third.Path;
            Assert.Equal( 0, view.Adjacent( tabs, 0, 1 ) );
            Assert.Equal( 1, view.Adjacent( tabs, 0, - 1 ) );
            state.ActivePath = First.Path;
            Assert.Equal( 2, view.Adjacent( tabs, 2, - 1 ) );
            state.Mode = WorkMode.Compare;
            Assert.Equal( 0, view.Adjacent( [ null, null ], 1, 1 ) );
            Assert.True( view.Adjacent( [ null ], 0, 1 ) is null );
            Assert.False( view.CanMove( First, 1 ) );
            return Task.CompletedTask;
        } );
    }

    // ce1b8628 and #646. A book whose strip was never shown can be reordered independently.
    [ Fact( DisplayName = "The first move initializes an unseen strip without reopening an explicitly empty one" ) ]
    public async Task InitializesTabStrip()
    {
        await WithTabs( ( view, state ) =>
        {
            state.OpenDocuments.Remove( Side );
            state.ActivePath = null;
            Assert.True( !view.CanMove( Second, - 1 ) && !state.OpenDocuments.ContainsKey( Side ) );
            state.Mode = WorkMode.Compare;
            Assert.Equal( 0, view.Reorder( Second, 0, false, () => Assert.Equal( 3, state.OpenDocuments[ Side ].Count ) ) );
            Assert.True( state.OpenDocuments[ Side ].SequenceEqual( [ Second.Path, First.Path, Third.Path ] ) );
            state.OpenDocuments[ Side ].Clear();
            Assert.True( view.Reorder( Second, 0, false, () => Assert.Fail() ) is null );
            Assert.Empty( state.OpenDocuments[ Side ] );
            return Task.CompletedTask;
        } );
    }

    // #577 and #584. Keep pin order when moving by keyboard or dropping on an absolute position.
    [ Fact( DisplayName = "A reordered tab stays in the unpinned part of the strip" ) ]
    public async Task ReordersUnpinnedTabs()
    {
        await WithTabs( ( view, state ) =>
        {
            state.PinnedDocuments[ Side ] = [ First.Path ];
            var captures = 0;
            Assert.True( view.Reorder( First, 1, true, Capture ) is null );
            Assert.True( view.Reorder( Third, 0, false, Capture ) is null );
            Assert.True( view.Reorder( Second, - 1, true, Capture ) is null );
            Assert.True( captures == 0 && view.CanMove( Second, 1 ) );
            Assert.Equal( 2, view.Reorder( Second, 1, true, Capture ) );
            Assert.True( state.OpenDocuments[ Side ].SequenceEqual( [ First.Path, Third.Path, Second.Path ] ) );
            Assert.True( view.Reorder( Second, 1, false, Capture ) == 1 && captures == 2 );
            Assert.True( state.PinnedDocuments[ Side ].Single() == First.Path );
            Assert.True( view.Reorder( Third, 1, false, () => state.PinnedDocuments[ Side ].Add( Second.Path ) ) is null );
            Assert.True( state.OpenDocuments[ Side ].SequenceEqual( [ First.Path, Second.Path, Third.Path ] ) );
            return Task.CompletedTask;
            void Capture() => captures ++;
        } );
    }

    // #439 and #654. The four drawing modes are mutually exclusive, and every placement uses the same active ID.
    [ Fact( DisplayName = "Ink commands switch tools and restore text selection on the second activation" ) ]
    public async Task SwitchesInkTools()
    {
        List<string> status = [];
        var changes = 0;
        DesignInkController input = new( () => throw new InvalidOperationException(), () => throw new InvalidOperationException(), () => changes ++, status.Add );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        new InkCommands( input ).Register( router, () => null );
        foreach ( var entry in InkCommands.Definitions )
        {
            Assert.True( await router.ExecuteAsync( entry.Id ) is null && InkCommands.Active( input.ActiveInkMode ) == entry.Id );
        }

        Assert.True( await router.ExecuteAsync( "ink-eraser" ) is null && input is { ActiveInkMode: null, DrawingTool: InkTool.Marker } );
        Assert.True( changes == 5 && status.Count == 5 );
    }

    // #579, #583 and #654. Floating replaces the second view. Redocking restores the same document without editing it.
    [ Fact( DisplayName = "Split and floating commands share a book tab and leave PDF focus alone" ) ]
    public async Task SharesSplitTabs()
    {
        await WithTabs( async ( view, state ) =>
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
            Assert.True( DocumentPaneCommands.Definitions.All( entry => router.HasHandler( entry.Id ) ) );
            Assert.True( await router.ExecuteAsync( "split-document-right" ) is not null && captured == 0 );
            pdf = false;
            Assert.True( await router.ExecuteAsync( "split-document-down" ) is null );
            Assert.Equal( DocumentSplitOrientation.Down, state.SplitOf( Side, First.Path )?.Orientation );
            Assert.True( await router.ExecuteAsync( "float-document" ) is null && captured == 2 );
            Assert.True( state.SplitOf( Side, First.Path ) is null && state.FloatingDocument?.Path == First.Path );
            Assert.True( await router.ExecuteAsync( DocumentPaneCommands.Close ) is not null );
            Assert.True( await router.ExecuteAsync( DocumentPaneCommands.Redock ) is null && closed == 1 );
            Assert.True( state.FloatingDocument is null && activated.Single() == First && messages.Count == 3 );
        } );
    }

    // #646, #632 and #604. Only the six stable IDs route. A PDF has no document to pin or close.
    [ Fact( DisplayName = "The shared router dispatches document actions only to the current view" ) ]
    public async Task RoutesCurrentView()
    {
        await WithTabs( async ( view, state ) =>
        {
            var count = 1;
            var pdf = false;
            // #709. Only an explicit book target can dismiss a tab when there is no chapter target.
            Action? dismiss = null;
            DocumentTabCommands commands = new( () => view, () => count, () => pdf, key => "sr " + key )
            {
                BookDismissal = () => dismiss
            };
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<int> directions = [];
            List<DocumentLocation> closed = [];
            List<DocumentLocation> pinned = [];
            commands.Register( router, Select, Move, tab => Record( closed, tab ), tab => Record( pinned, tab ) );
            foreach ( var entry in DocumentTabCommands.Navigation.Concat( DocumentTabCommands.Pinning ) )
            {
                Assert.True( router.HasHandler( entry.Id ) && !router.HasHandler( entry.Id + "-unknown" ) );
            }

            Assert.Equal( "sr OpenAnotherDocumentToSwitchTabs", await router.ExecuteAsync( "next-document-tab" ) );
            count = 3;
            Assert.True( await router.ExecuteAsync( "previous-document-tab" ) is null && directions is [ - 1 ] );
            Assert.True( await router.ExecuteAsync( "next-document-tab" ) is null && directions is [ - 1, 1 ] );
            state.ActivePath = Second.Path;
            Assert.True( await router.ExecuteAsync( "move-tab-left" ) is null );
            Assert.True( await router.ExecuteAsync( "move-tab-right" ) is null );
            Assert.True( directions is [ - 1, 1, - 1, 1 ] );
            state.PinnedDocuments[ Side ] = [ First.Path ];
            Assert.True( await router.ExecuteAsync( "move-tab-left" ) == "sr MoveOnlyBetweenUnpinnedTabs" && directions.Count == 4 );
            pdf = true;
            Assert.Equal( "sr SelectAnOpenBookDocumentToReorder", await router.ExecuteAsync( "pin-document-tab" ) );
            Assert.Equal( "sr SelectAnOpenBookDocumentToClose", await router.ExecuteAsync( "close-document" ) );
            var dismissed = 0;
            dismiss = () => dismissed ++;
            Assert.Null( await router.ExecuteAsync( "close-document" ) );
            Assert.Equal( 1, dismissed );
            Assert.Empty( closed );
            pdf = false;
            Assert.True( await router.ExecuteAsync( "pin-document-tab" ) is null && pinned.Single() == Second );
            state.ActivePath = Third.Path;
            Assert.True( await router.ExecuteAsync( "close-document" ) is null && closed.Single() == Third );
            Assert.Equal( 1, dismissed );
            view.Dispose();
            Assert.Equal( "sr WorkspaceNotIncluded", router.Unavailable( "next-document-tab" ) );
            Assert.True( view.Reorder( Second, 1, true, () => Assert.Fail() ) is null );
            return;
            Task Select( int direction )
            {
                directions.Add( direction );
                return Task.CompletedTask;
            }

            Task Move( DocumentLocation location, int direction )
            {
                Assert.True( location == Second );
                return Select( direction );
            }

            static Task Record( List<DocumentLocation> targets, DocumentLocation tab )
            {
                targets.Add( tab );
                return Task.CompletedTask;
            }
        } );
    }

    private async Task WithTabs( Func<DocumentSurfacesSession, WorkspaceState, Task> verify )
    {
        var book = await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ), ( Third.Path, "<p>C</p>" ) );
        var session = new EditingSession();
        session.SetBook( Side, book );
        session.Workspace.Mode = WorkMode.Edit;
        session.Workspace.OpenDocumentPathsFor( Side, book );
        using var scope = new SessionScope<EditingSession>( Factory, session );
        await verify( scope.Find<DocumentSurfacesSession>()!, session.Workspace );
        Assert.True( session is { CanUndo: false, Buffers.Count: 0 } );
    }
}
