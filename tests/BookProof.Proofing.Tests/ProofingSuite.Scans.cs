using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Proofing.Tests;

public sealed partial class ProofingSuite
{
    // #680 and #646. A temporary ribbon choice must not change project defaults or follow another workspace.
    [ Fact ]
    public async Task ScopeChoiceStaysWithItsWorkspace()
    {
        var session = await Open();
        var state = session.Workspace;
        var commands = new ProofingScopeCommands();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var refreshed = 0;
        var refusal = "selection";
        commands.Register( router, () => state, () => refreshed ++, () => refusal, () => null );
        Assert.Equal( refusal, await router.ExecuteAsync( "proof-scope-selection" ) );
        Assert.Equal( 0, refreshed );
        refusal = null;
        Assert.Null( await router.ExecuteAsync( "proof-scope-selection" ) );
        Assert.Equal( 1, refreshed );
        Assert.Equal( ProofingScopeKind.Selection, commands.Current( state ) );
        var selected = true;
        var scope = commands.Capture( session, () => new( 4, 1, () => selected ), ( _, _ ) => [ ( Chapter, "first" ) ] );
        Assert.True( commands.IsCurrent( scope, session, () => null ) );
        selected = false;
        Assert.False( commands.IsCurrent( scope, session, () => null ) );
        Assert.Equal( ProofingScopeKind.Book, commands.Current( ( await Open() ).Workspace ) );
        commands.Reset();
        Assert.Equal( ProofingScopeKind.Book, commands.Current( state ) );
    }

    // #680. Ignore all must stay inside the original selection even when the user selected backwards.
    [ Fact ]
    public async Task IgnoreRulePreservesRangeAndLanguage()
    {
        var session = await Open();
        ProofingScope request = new( session, session.Project.After!, session.ChangeVersion, ProofingScopeKind.Selection,
            Chapter, new( 16, 10, () => true ), [], "Selection" );
        ProofingDiagnostic issue = new( Chapter, new( 10, 3 ), "the", Language: "en", MatchText: "the", Kind: ProofingDiagnosticKind.Spelling );
        var rule = request.IgnoreRule( issue );
        Assert.NotNull( rule );
        Assert.True( rule.Matches( issue ) );
        Assert.True( rule.Matches( issue with
        {
            Range = new( 13, 3 )
        } ) );
        Assert.False( rule.Matches( issue with
        {
            Range = new( 14, 3 )
        } ) );
        Assert.False( rule.Matches( issue with
        {
            Path = "second.xhtml"
        } ) );
        Assert.False( rule.Matches( issue with
        {
            Language = "fr"
        } ) );
        Assert.Null( request.IgnoreRule( issue with
        {
            MatchText = null
        } ) );
    }

    // #680. The module owns range edits while Core preserves their stored coordinates and fingerprint.
    [ Fact ]
    public void ReverseSelectionCanRestorePartOfMergedExclusion()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Book</title></head><body><p>abcdefgh</p></body></html>";
        var start = source.IndexOf( "abcdefgh", StringComparison.Ordinal );
        var first = ProofingRanges.Change( [], Chapter, source, start, start + 4, true );
        var merged = ProofingRanges.Change( first, Chapter, source, start + 8, start + 4, true );
        Assert.Equal( 8, Assert.Single( merged ).Length );
        var restored = ProofingRanges.Change( merged, Chapter, source, start + 6, start + 2, false );
        Assert.Equal( [ start, start + 6 ], restored.Select( range => range.Start ) );
        Assert.All( restored, range =>
        {
            Assert.Equal( 2, range.Length );
            Assert.True( range.MatchesSource( source ) );
        } );
    }

    // #646 and #285–287. Direct checks choose a single provider without rewriting the next combined run.
    [ Fact( DisplayName = "Provider checks retain the project defaults and recheck the active scope before dispatch" ) ]
    public async Task RechecksDefaults()
    {
        var session = await Open();
        using var view = new SessionScope<EditingSession>( Factory, session );
        ProofingSession? current = null;
        var kind = ProofingScopeKind.Book;
        var settings = new ProofingSettings( Live: true, CheckSpelling: false );
        session.Workspace.Proofing = settings;
        var version = session.ChangeVersion;
        List<ProofingSettings> runs = [];
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        ProofingScanCommands commands = new( () => current, () => kind, () => "selection", () => "section", key => "sr " + key );
        commands.Register( router, Run, Unexpected, Unexpected, Unexpected, Unexpected );
        Assert.Equal( "section", router.Unavailable( ProofingScanCommands.MixedScripts ) );
        Assert.Equal( "section", router.Unavailable( ProofingScanCommands.RepeatedPassages ) );
        var ids = ProofingScanCommands.Cleanup.Concat( ProofingScanCommands.Providers ).Concat( ProofingScanCommands.Combined ).Select( entry => entry.Id ).ToArray();
        Assert.True( ids is [ "cleanup-ligatures", "proof-ocr", "proof-spelling", "proof-grammar", "proof-typography", "proof-check" ] );
        AssertUnavailable( router, ids, "sr WorkspaceNotIncluded", "proof-check-other" );
        current = view.Find<ProofingSession>();
        kind = ProofingScopeKind.Selection;
        Assert.True( ids.All( id => router.Unavailable( id ) == "selection" ) );
        kind = ProofingScopeKind.Section;
        Assert.True( await router.ExecuteAsync( "proof-check" ) == "section" && runs.Count == 0 );
        kind = ProofingScopeKind.Book;
        Assert.True( ids.All( id => router.Unavailable( id ) is null ) );
        foreach ( var id in ids.Skip( 2 ) )
        {
            Assert.True( await router.ExecuteAsync( id ) is null );
        }

        Assert.True( runs is [ { CheckOcr: false, CheckSpelling: true, CheckGrammar: false, CheckTypography: false, Live: true }, { CheckOcr: false, CheckSpelling: false, CheckGrammar: true, CheckTypography: false, Live: true }, { CheckOcr: false, CheckSpelling: false, CheckGrammar: false, CheckTypography: true, Live: true }, _ ] );
        Assert.True( runs[ 3 ] == settings && session.Workspace.Proofing == settings && session.ChangeVersion == version );
        // #704 and #285–287. Only a provider in the owner table can override the project defaults.
        Assert.Throws<ArgumentOutOfRangeException>( "command", () => ProofingScanCommands.Settings( "proof-check-other", settings ) );
        session.Workspace.Proofing = settings with
        {
            OcrProvider = OcrProofingProvider.Disabled
        };
        Assert.True( await router.ExecuteAsync( "proof-ocr" ) == "sr OcrProofingProviderUnavailable" && router.Unavailable( "proof-check" ) is null );
        var buffer = session.Open( BookSide.Revision, Chapter );
        session.UpdateDraft( buffer, "<p>" );
        Assert.True( ids.All( id => router.Unavailable( id ) == "sr FixTheInvalidSourceDraftBeforeTransformingIt" ) );
        return;
        Task Run( string id )
        {
            runs.Add( ProofingScanCommands.Settings( id, session.Workspace.Proofing ) );
            return Task.CompletedTask;
        }
    }

    // #646, #602 (f472fab4) and GuiSuite.TextTransforms.InspectOcrCandidate. An obsolete pass cannot publish a partial list.
    [ Fact( DisplayName = "Scans keep chapter order and apply an exclusion only to its source while its fingerprint matches" ) ]
    public void ScansInChapterOrder()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Other</title></head><body><p>An exam-\nple of a split word.</p></body></html>";
        const string second = "second.xhtml";
        var offset = source.IndexOf( '-', StringComparison.Ordinal );
        var exclusions = ProofingRanges.Change( [], Chapter, source, offset, offset + 2, true );
        ScopedProofingSource first = new( Chapter, source, 0, source.Length, exclusions );
        var next = first with
        {
            Path = second
        };
        var changed = first with
        {
            Text = source.Replace( "An exam", "an exam", StringComparison.Ordinal )
        };
        ProofingScan scan = new( [ first, next, changed ], "en" );
        var ocr = scan.InspectOcr( [], [], CancellationToken.None );
        Assert.True( ocr is [ { Path: second }, { Path: Chapter } ] && ocr.All( item => item.Finding.Range.Offset == offset ) );
        Assert.Empty( scan.InspectOcr( [ new( ProofingRuleKind.OcrLineWrap, null ) ], [], CancellationToken.None ) );
        ProofingSettings options = new( CheckGrammar: false, CheckSpelling: false, CheckTypography: false );
        var completed = new List<int>();
        var findings = scan.Inspect( options, new( null ), new ScanProgress( completed.Add ), CancellationToken.None );
        Assert.True( completed is [ 1, 2, 3 ] && findings is [ { Path: second }, { Path: Chapter } ] );
        using var cancel = new CancellationTokenSource();
        var stop = new ScanProgress( count =>
        {
            if ( count == 3 )
            {
                cancel.Cancel();
            }
        } );
        Assert.True( Throws<OperationCanceledException>( () => scan.Inspect( options, new( null ), stop, cancel.Token ) ) );
    }

    private sealed class ScanProgress( Action<int> report ) : IProgress<int>
    {
        public void Report( int value ) => report( value );
    }
}
