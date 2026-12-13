using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Proofing.Tests;

internal sealed partial class ProofingSuite
{
    private async Task ScanCommands( IServiceScopeFactory factory )
    {
        // #646 and #285–287. Direct checks choose a single provider without rewriting the next combined run.
        await Test( "Provider checks retain the project defaults and recheck the active scope before dispatch",
            async () =>
        {
            var session = await Open();
            using var view = new SessionScope<EditingSession>( factory, session );
            ProofingSession? current = null;
            var kind = ProofingScopeKind.Book;
            var settings = new ProofingSettings( Live: true, CheckSpelling: false );
            session.Workspace.Proofing = settings;
            var version = session.ChangeVersion;
            List<ProofingSettings> runs = [];
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ProofingScanCommands commands = new( () => current, () => kind, () => "selection", () => "section", key => "sr " + key );
            commands.Register( router, Run, Unexpected, Unexpected );
            var ids = ProofingScanCommands.Cleanup.Concat( ProofingScanCommands.Providers ).Concat( ProofingScanCommands.Combined )
                .Select( entry => entry.Id ).ToArray();
            Check( ids is [ "cleanup-ligatures", "proof-ocr", "proof-spelling", "proof-grammar", "proof-typography", "proof-check" ] );
            Check( ids.All( id => router.Unavailable( id ) == "sr WorkspaceNotIncluded" ) && !router.HasHandler( "proof-check-other" ) );
            current = view.Find<ProofingSession>();
            kind = ProofingScopeKind.Selection;
            Check( ids.All( id => router.Unavailable( id ) == "selection" ) );
            kind = ProofingScopeKind.Section;
            Check( await router.ExecuteAsync( "proof-check" ) == "section" && runs.Count == 0 );
            kind = ProofingScopeKind.Book;
            Check( ids.All( id => router.Unavailable( id ) is null ) );
            foreach ( var id in ids.Skip( 2 ) )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            Check( runs is [
            { CheckOcr: false, CheckSpelling: true, CheckGrammar: false, CheckTypography: false, Live: true },
            { CheckOcr: false, CheckSpelling: false, CheckGrammar: true, CheckTypography: false, Live: true },
            { CheckOcr: false, CheckSpelling: false, CheckGrammar: false, CheckTypography: true, Live: true },
                _
            ] );
            Check( runs[ 3 ] == settings && session.Workspace.Proofing == settings && session.ChangeVersion == version );
            session.Workspace.Proofing = settings with
            {
                OcrProvider = OcrProofingProvider.Disabled
            };
            Check( await router.ExecuteAsync( "proof-ocr" ) == "sr OcrProofingProviderUnavailable" && router.Unavailable( "proof-check" ) is null );
            var buffer = session.Open( BookSide.Revision, Chapter );
            session.UpdateDraft( buffer, "<p>" );
            Check( ids.All( id => router.Unavailable( id ) == "sr FixTheInvalidSourceDraftBeforeTransformingIt" ) );
            return;

            Task Run( string id )
            {
                runs.Add( ProofingScanCommands.Settings( id, session.Workspace.Proofing ) );
                return Task.CompletedTask;
            }
        } );
        // #646, #602 (f472fab4) and GuiSuite.TextTransforms.InspectOcrCandidate. An obsolete pass cannot publish a partial list.
        await Test( "Scans keep chapter order and apply an exclusion only to its source while its fingerprint matches",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Other</title></head><body><p>An exam-\nple of a split word.</p></body></html>";
            const string second = "second.xhtml";
            var offset = source.IndexOf( '-', StringComparison.Ordinal );
            var exclusions = ProofingExclusion.Change( [], Chapter, source, offset, offset + 2, true );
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
            Check( ocr is [ { Path: second }, { Path: Chapter } ] && ocr.All( item => item.Finding.Range.Offset == offset ) );
            Check( scan.InspectOcr( [ new( ProofingRuleKind.OcrLineWrap, null ) ], [], CancellationToken.None ).Count == 0 );
            ProofingSettings options = new( CheckGrammar: false, CheckSpelling: false, CheckTypography: false );
            var completed = new List<int>();
            var findings = scan.Inspect( options, new( null ), new ScanProgress( completed.Add ), CancellationToken.None );
            Check( completed is [ 1, 2, 3 ] && findings is [ { Path: second }, { Path: Chapter } ] );
            using var cancel = new CancellationTokenSource();
            var stop = new ScanProgress( count =>
            {
                if ( count == 3 )
                {
                    cancel.Cancel();
                }
            } );
            Check( Throws<OperationCanceledException>( () => scan.Inspect( options, new( null ), stop, cancel.Token ) ) );
            return Task.CompletedTask;
        } );
    }

    private sealed class ScanProgress( Action<int> report ) : IProgress<int>
    {
        public void Report( int value ) => report( value );
    }
}
