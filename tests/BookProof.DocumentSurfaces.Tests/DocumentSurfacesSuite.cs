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

    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new DocumentSurfacesModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await SynchronizedPositions();

        // #652: zoom in a book and zoom in a uniform comparison have different owners even for the same path.
        await Test( "Book zoom applies across chapters and preserves independent values in uniform comparison",
            async () =>
        {
            var session = new EditingSession();
            session.SetBook( Side, await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ) ) );
            var state = session.Workspace;
            BookZoom.Apply( session, Side, 1.5, false );
            Check( state.ViewFor( Side, First.Path ).Zoom == 1.5 && state.ViewFor( Side, Second.Path ).Zoom == 1.5 );
            BookZoom.Apply( session, Side, double.MaxValue, true );
            Check( state.UniformComparison.Zoom == DocumentViewState.MaximumZoom );
            Check( state.ViewFor( Side, First.Path ).Zoom == 1.5 && !session.CanUndo );
        } );

        // #654 and #656: swapping panes or hiding the reference in three-way Compare does not change the active book.
        await Test( "Book panes follow the workspace and keep their original roles",
            () =>
        {
            var state = new WorkspaceState
            {
                Mode = WorkMode.Edit,
                TextPanesSwapped = true,
                ActiveSide = BookSide.Revision
            };
            Check( DocumentPanes.VisibleSides( state, false ).Length == 0 );
            Check( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision ] );
            state.Mode = WorkMode.Compare;
            state.OriginalReferenceHidden = true;
            Check( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision, BookSide.Original ] );
            state.ThreeWay = true;
            Check( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision ] );
            Check( state.ActiveSide == BookSide.Revision );
            return Task.CompletedTask;
        } );

        // #654 and #656. The active caret and anchor must not swap when Design reports a backward range.
        await Test( "A backward Design range retains both source offsets when the paragraph shrinks",
            () =>
        {
            SourceBuffer buffer = new( Side, First.Path, "<p>text</p>", false );
            var selected = LinkedEditors.DesignSelection( buffer, 2, "", 7, - 1, 4, 7, 3 );
            Check( selected.Direction == SelectionDirection.Backward );
            Check( selected.Anchor is { TextOffset: 4, SourceOffset: 7, BlockIndex: 2, ElementId: null } );
            Check( selected.Active is { TextOffset: 0, SourceOffset: 3, BlockIndex: 2, ElementId: null } );
            return Task.CompletedTask;
        } );

        // #656. Explicit navigation follows only a locked group containing its leader. Hidden scans stay untouched.
        await Test( "A selected change targets only the visible linked panes",
            () =>
        {
            WorkspaceState state = new() { SyncMode = SynchronizationMode.Locked, SyncGroup = SyncPanes.All };
            Check( ChangeNavigator.Targets( state, SyncPanes.Revision, SyncPanes.Books ) == ( SyncPanes.Books, true ) );
            state.SyncGroup = SyncPanes.Books;
            Check( ChangeNavigator.Targets( state, SyncPanes.Pdf, SyncPanes.All ) == ( SyncPanes.Pdf, false ) );
            state.SyncMode = SynchronizationMode.Manual;
            Check( ChangeNavigator.Targets( state, SyncPanes.Original, SyncPanes.All ) == ( SyncPanes.Original, false ) );
            return Task.CompletedTask;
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

        // #581. A range belongs to Design only when it spans known, distinct blocks, in either direction.
        await WithTabs( "Design leaves local caret movement to the paragraph and owns cross-block ranges in both directions",
            ( _, _ ) =>
        {
            var first = First with { BlockIndex = 0 };
            var last = First with { BlockIndex = 2 };
            Check( DesignRangeController.AcrossBlocks( new( first, last ) ) );
            Check( DesignRangeController.AcrossBlocks( new( last, first ) ) );
            Check( !DesignRangeController.AcrossBlocks( new( first, first with { TextOffset = 2 } ) ) );
            Check( !DesignRangeController.AcrossBlocks( new( first, First ) ) );
            Check( !DesignRangeController.AcrossBlocks( null ) );
            return Task.CompletedTask;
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
