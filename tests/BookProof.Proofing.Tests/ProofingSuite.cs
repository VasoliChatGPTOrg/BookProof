using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Findings;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Proofing.Tests;

public sealed partial class ProofingSuite : BookFixtureSuite
{
    private const string Chapter = "first.xhtml";

    private static async Task<EditingSession> Open()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( Chapter, "<p lang='en'>First paragraph</p>" ) ) );
        session.Workspace.Workspace = WorkspaceKind.Review;
        return session;
    }

    private static Task Unexpected() => throw new InvalidOperationException();
    // #680 and GuiSuite.ProofingDictionaries. A stale personal dictionary edit must leave the concurrent update intact.
    [ Fact( DisplayName = "A competing dictionary edit preserves the newer terms" ) ]
    public async Task PreservesDictionaryUpdates()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-dictionary" );
        try
        {
            var path = Path.Combine( directory.FullName, "terms.json" );
            var first = new PersonalProofingDictionary( path );
            var second = new PersonalProofingDictionary( path );
            var previous = first.Current;
            ProofingTerm term = new( "fr", "livre" );
            await second.ReplaceAsync( second.Current, [ term ], CancellationToken.None );
            try
            {
                await first.ReplaceAsync( previous, [ new( "fr", "café" ) ], CancellationToken.None );
                throw new CheckFailedException( "A stale dictionary edit was accepted" );
            }
            catch ( InvalidDataException )
            {
                Assert.True( ( await first.RefreshAsync( CancellationToken.None ) ).Single() == term );
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #680 and #681. Ignore once follows the local context. A superseded scan cannot discard the ignore or publish an older queue.
    [ Fact( DisplayName = "Only a current proofing scan may replace the queue and its temporary ignores" ) ]
    public async Task RejectsStaleScans()
    {
        var session = await Open();
        var registry = new FindingsRegistry();
        var published = 0;
        var results = new ProofingResults( registry, () => published ++ );
        ProofingDiagnostic issue = new( Chapter, new( 2, 1 ), "x" );
        ProofingScope scope = new( session, session.Project.After!, session.ChangeVersion, ProofingScopeKind.Section, Chapter, null, [ new( Chapter, "abx", 0, 3, [] ) ], "Section" );
        var changed = scope with
        {
            Sources = [ new( Chapter, "cdx", 0, 3, [] ) ]
        };
        Assert.True( results.Publish( Begin(), scope, new(), [ issue ] ) );
        // #680. A rescan can publish the same finding while its confirmation dialog is open.
        var confirmed = results.Current( session )!;
        Assert.True( results.Publish( Begin(), scope, new(), [ issue ] ) );
        var queue = results.Current( session )!;
        Assert.True( !confirmed.MatchesConfirmation( queue, issue, issue ) );
        Assert.True( queue.MatchesConfirmation( queue, issue, issue ) );
        Assert.True( !queue.MatchesConfirmation( queue, issue, null ) );
        Assert.True( queue.MatchesConfirmation( queue, null, issue ) );
        Assert.True( results.IgnoreOnce( queue, issue ) );
        Assert.True( results.Current( session )!.Open.IsEmpty );
        var late = Begin();
        var latest = Begin();
        // #648 and #654. Only a published queue may clear the active finding and refresh the host commands.
        var before = published;
        Assert.True( !results.Publish( late, changed, new(), [ issue ] ) );
        Assert.True( published == before );
        Assert.True( results.Publish( latest, scope, new(), [ issue ] ) );
        Assert.True( published == before + 1 );
        Assert.True( !results.Current( session )!.Findings.Any() && results.Ignored( session ).Single().Finding == issue );
        Assert.True( results.Publish( Begin(), changed, new(), [ issue ] ) );
        Assert.True( results.Current( session )!.Open.Single() == issue && !results.Ignored( session ).Any() );
        results.Clear( session );
        Assert.True( results.Current( session ) is null );
        return;

        FindingsRun Begin() => registry.Begin( FindingSource.Proofing, scope.Input );
    }

    // #650 and #677: source corrections and dictionary selection must use the same inherited language.
    [ Fact( DisplayName = "Proofing uses the language of the selected text and escapes XHTML corrections" ) ]
    public void EscapesCorrections()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p lang='en'>teh</p></body></html>";
        var start = source.IndexOf( "teh", StringComparison.Ordinal );
        var end = start + 3;
        var term = ProofingSelection.CaptureSelection( source, start, end, "sr", ct: TestContext.Current.CancellationToken );
        Assert.True( term == ( "teh", "en" ) );
        AutocorrectOptions options = new( Enabled: true );
        AutocorrectRule[] rules = [ new( "en", "teh", "the &" ) ];
        Assert.True( options.ForXhtmlBoundary( source, end, " ", "sr", rules )?.After == "the &amp; " );
        Assert.True( options.ForTypedBoundary( term.Text, term.Text.Length, " ", "sr", rules ) is null );
    }

    // #646 and #471. Preserve the three palette entries from 7b77a439 and keep the panel and ribbon actions exact.
    [ Fact( DisplayName = "The navigation group contains ten exact handlers and keeps the three catalog entries" ) ]
    public void RegistersExactHandlers()
    {
        Assert.True( ProofingCommands.Panel is [ ( "issue-navigation", "RibbonNavigateProofingIssues", "list" ) ] );
        Assert.True( ProofingCommands.Steps is [ ( "proof-issue-previous", "RibbonPreviousIssue", "previous" ), ( "proof-issue-next", "RibbonNextIssue", "next" ) ] );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        ProofingCommands commands = new( () => null, () => null, () => true, () => true, key => key );
        var ids = commands.Register( router, Unexpected, _ => Unexpected(), Unexpected, () => throw new InvalidOperationException() );
        Assert.True( ids is [ "issue-navigation", "proof-issue-previous", "proof-issue-reveal", "proof-issue-next", "proof-filter-all", "proof-filter-spelling", "proof-filter-grammar", "proof-filter-ocr", "proof-filter-typography", "proof-filter-unresolved" ] );
        Assert.True( ids.All( id => router.Unavailable( id ) == "WorkspaceNotIncluded" ) );
        Assert.True( !router.HasHandler( "proof-filter-unknown" ) && !router.HasHandler( "proof-issue-unknown" ) );
    }

    // #661 and GuiSuite.ProofingIssuesPanel. Navigation starts at the selected row even when it no longer counts as open.
    [ Fact( DisplayName = "Resolved findings remain selectable and navigation wraps only through open findings" ) ]
    public void NavigatesOpenFindings()
    {
        ProofingDiagnostic first = new( Chapter, new( 2, 1 ), "x" );
        ProofingDiagnostic accepted = new( Chapter, new( 4, 1 ), "y" );
        ProofingDiagnostic last = new( Chapter, new( 6, 1 ), "z" );
        ProofingList list = new( [ new( first, FindingResolution.Open ), new( accepted, FindingResolution.Accepted ), new( last, FindingResolution.Open ) ], accepted );
        Assert.True( list.ContainsActive );
        Assert.Equal( 0, list.Position );
        Assert.Equal( [ first, last ], list.Unresolved );
        Assert.True( list.Next( - 1 ) == first && list.Next( 1 ) == last );
        ProofingList end = new( list.Rows, last );
        Assert.True( end.Position == 2 && end.Next( 1 ) == first );
        ProofingList hidden = new( [ new( first, FindingResolution.Ignored ) ], last );
        Assert.False( hidden.ContainsActive );
        Assert.Empty( hidden.Unresolved );
        Assert.Null( hidden.Next( - 1 ) );
    }

    // #602 (827e427b), #648 and #661. Workspace selection is local to a view even when two views share the same book.
    [ Fact( DisplayName = "Custom layouts retain separate query and category without changing the session or another window" ) ]
    public async Task SeparatesViewQueries()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithView( factory,
            async ( session, view, router ) =>
        {
            using var peer = new SessionScope<EditingSession>( factory, session );
            var second = peer.Find<ProofingSession>()!;
            var version = session.ChangeVersion;
            Assert.True( view.EnterWorkspace( null ) && !view.EnterWorkspace( null ) );
            ProofingDiagnostic selected = new( Chapter, new( 2, 1 ), "x" );
            view.SelectFinding( selected );
            Assert.True( !view.EnterWorkspace( null ) && view.ActiveFinding == selected && second.ActiveFinding is null );
            view.SetSearch( null, "ﬀ" );
            Assert.True( await router.ExecuteAsync( "proof-filter-spelling" ) is null );
            Assert.True( view.Filters( null ) == new ProofingFilters( ProofingFilter.Spelling, "ﬀ" ) );
            Assert.True( second.Filters( null ) == default );
            session.Workspace.Workspace = WorkspaceKind.Structure;
            Assert.True( view.EnterWorkspace( null ) && view.Filters( null ) == default && view.ActiveFinding is null );
            view.SetSearch( null, "ﬃ" );
            session.Workspace.Workspace = WorkspaceKind.Review;
            Assert.True( view.EnterWorkspace( null ) && view.Filters( null ).Search == "ﬀ" );
            Assert.True( await router.ExecuteAsync( "proof-filter-all" ) is null );
            Assert.True( view.Filters( null ) == new ProofingFilters( ProofingFilter.All, "ﬀ" ) );
            Assert.True( view.EnterWorkspace( "first" ) && view.Filters( "first" ) == default );
            view.SetSearch( "first", "term" );
            Assert.True( view.EnterWorkspace( "second" ) && view.Filters( "second" ) == default );
            Assert.True( view.EnterWorkspace( "first" ) && view.Filters( "first" ).Search == "term" );
            Assert.True( session.ChangeVersion == version && !session.CanUndo );
        } );
    }

    // #464 (fe4c1153) and #602. Resolution and language/rule exclusions must agree with the panel and correction commands.
    [ Fact( DisplayName = "Each category keeps its own findings and respects rule and language exclusions" ) ]
    public async Task FiltersCategories()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithView( factory,
            async ( session, view, router ) =>
        {
            var state = session.Workspace;
            ProofingDiagnostic item = new( Chapter, new( 2, 1 ), "x", Language: "en" );
            foreach ( var kind in Enum.GetValues<ProofingDiagnosticKind>() )
            {
                Assert.True( await router.ExecuteAsync( "proof-filter-" + kind.ToString().ToLowerInvariant() ) is null );
                var filters = view.Filters( null );
                foreach ( var candidate in Enum.GetValues<ProofingDiagnosticKind>() )
                {
                    var diagnostic = item with
                    {
                        Kind = candidate
                    };
                    Assert.True( filters.Includes( state, diagnostic, false ) == ( candidate == kind ) );
                }
            }

            var ocr = item with
            {
                OcrArtifact = OcrArtifact.LineWrap
            };
            Assert.True( await router.ExecuteAsync( "proof-filter-ocr" ) is null );
            Assert.True( view.Filters( null ).Includes( state, ocr, true ) );
            state.DisabledProofingRules.Add( new( ProofingRuleKind.OcrLineWrap, "en" ) );
            Assert.True( !view.Filters( null ).Includes( state, ocr, true ) );
            Assert.True( await router.ExecuteAsync( "proof-filter-unresolved" ) is null );
            var unresolved = view.Filters( null );
            Assert.True( unresolved.Includes( state, item, true ) && !unresolved.Includes( state, item, false ) );
            state.DisabledProofingLanguages.Add( "EN" );
            Assert.True( !unresolved.Includes( state, item, true ) );
        } );
    }

    // #646 and #464 (b89563e3). A live result may retire before the next command, independent of the filter.
    [ Fact( DisplayName = "Navigation rechecks book, result and selection while filters only require the revision" ) ]
    public async Task RechecksNavigation()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = new EditingSession();
        using var scope = new SessionScope<EditingSession>( factory, session );
        var view = scope.Find<ProofingSession>()!;
        var current = false;
        var selected = false;
        var refreshes = 0;
        List<int> steps = [];
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        ProofingCommands commands = new( () => view, () => "custom", () => current, () => selected, key => "sr " + key );
        commands.Register( router, Unexpected, direction =>
        {
            steps.Add( direction );
            return Task.CompletedTask;
        }, () => Task.CompletedTask, () => refreshes ++ );
        Assert.True( await router.ExecuteAsync( "proof-filter-grammar" ) == "sr OpenARevisionEPUBFirst" );
        session.SetBook( BookSide.Revision, ( await Open() ).Project.After! );
        Assert.True( await router.ExecuteAsync( "proof-filter-grammar" ) is null && refreshes == 1 );
        Assert.True( view.Filters( "custom" ).Category == ProofingFilter.Grammar && view.Filters( null ) == default );
        Assert.True( await router.ExecuteAsync( "issue-navigation" ) == "sr ProofingQueueRequiresCheck" );
        current = true;
        Assert.True( await router.ExecuteAsync( "proof-issue-reveal" ) == "sr SelectProofingIssueFirst" );
        selected = true;
        Assert.True( await router.ExecuteAsync( "proof-issue-reveal" ) is null );
        Assert.True( await router.ExecuteAsync( "proof-issue-previous" ) is null );
        Assert.True( await router.ExecuteAsync( "proof-issue-next" ) is null );
        current = false;
        Assert.True( await router.ExecuteAsync( "proof-issue-next" ) == "sr ProofingQueueRequiresCheck" );
        Assert.True( steps.SequenceEqual( [ - 1, 1 ] ) );
        scope.Dispose();
        Assert.True( view.Filters( "custom" ) == default && !view.EnterWorkspace( "custom" ) );
    }

    private static async Task WithView( IServiceScopeFactory factory, Func<EditingSession, ProofingSession, CommandRegistry<ICommandDeclaration>, Task> run )
    {
        var session = await Open();
        using var scope = new SessionScope<EditingSession>( factory, session );
        var view = scope.Find<ProofingSession>()!;
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        ProofingCommands commands = new( () => view, () => null, () => false, () => false, key => key );
        commands.Register( router, Unexpected, _ => Unexpected(), Unexpected, () =>
        {
        } );
        await run( session, view, router );
    }
}
