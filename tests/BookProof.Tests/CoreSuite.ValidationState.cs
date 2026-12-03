namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ValidationStateChecks()
    {
        await Test( "Draft review analyzes a private valid snapshot without changing committed analysis or books",
            async () =>
        {
            var session = new EditingSession();
            session.SetBook( BookSide.Original, await Sample( "revision.epub" ) );
            session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
            var analysis = new ReviewAnalysis();
            await analysis.PrepareAsync( session.Project, session.ChangeVersion );
            var committed = analysis.Comparison;
            var validation = analysis.Validation;
            var book = session.Project.After!;
            var source = book.GetDocumentSource( "book.xhtml" );
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            session.UpdateDraft( buffer, source.Replace( "universal", "restricted" ) );

            var preview = await analysis.PreviewDraftsAsync( session );
            Check( preview?.Version == session.ChangeVersion );
            Check( preview?.Comparison?.After.Text.Contains( "restricted", StringComparison.Ordinal ) == true );
            Check( preview?.Validation.Version == session.ChangeVersion );
            Check( ReferenceEquals( analysis.Comparison, committed ) && ReferenceEquals( analysis.Validation, validation ) );
            Check( book.GetDocumentSource( buffer.Path ) == source, "Draft analysis changed committed XHTML" );

            session.UpdateDraft( buffer, "<html" );
            Check( await analysis.PreviewDraftsAsync( session ) is null );
            Check( buffer.Draft == "<html" && buffer.Error is not null );
        } );

        await Test( "Validation owns one immutable finding enumeration and cached typed counts without changing raw severity codes",
            () =>
        {
            var sourced = new InspectionRow( "Issues", "Located error", "value", "one.xhtml", "Error" )
            {
                Source = new( BookSide.Revision, "one.xhtml", "<p>checked</p>" )
            };
            InspectionRow[] rows = [ new( "Issues", "Book error", "value", "book", "Error" ), sourced,
                new( "Issues", "Warning", "value", "book", "Warning" ), new( "Issues", "Suggestion", "value", "book", "Custom" ) ];
            var enumerations = 0;
            IEnumerable<InspectionRow> Findings()
            {
                enumerations ++;
                if ( enumerations > 1 )
                {
                    throw new InvalidOperationException( "Findings were enumerated twice." );
                }
                foreach ( var row in rows )
                {
                    yield return row;
                }
            }
            var check = new ValidationCheck( Version: 3, Findings: Findings() );
            rows[ 0 ] = rows[ 0 ] with
            {
                Severity = "Info"
            };
            Check( check.Issues[ 0 ].Severity == "Error" && check.Counts == new FindingCounts( 2, 1, 1 ) && ReferenceEquals( check.FirstError, sourced ) );
            Check( check.Issues[ 3 ].Severity == "Custom" && check.Issues[ 3 ].Level == FindingLevel.Suggestion );
            Check( check.BlocksExport( new() ) && !check.BlocksExport( new()
            {
                BlockExportOnErrors = false
            } ) );
            Check( new ValidationCheck( Failure: "Inspector failed" ).BlocksExport( new()
            {
                BlockExportOnErrors = false
            } ) );
            var extended = check.Issues.Add( rows[ 0 ] );
            Check( extended.Length == 5 && check.Issues.Length == 4 && check.Counts.Errors == 2 && enumerations == 1 );
            return Task.CompletedTask;
        } );

        await Test( "Validation phase prioritizes missing failed pending and invalid draft states without treating view changes as content edits",
            async () =>
        {
            var session = new EditingSession();
            var analysis = new ReviewAnalysis();
            Check( analysis.StateFor( session ).Phase == ValidationPhase.NoRevision );
            session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
            Check( analysis.StateFor( session ).Phase == ValidationPhase.Pending );
            Check( await analysis.PrepareAsync( session.Project, session.ChangeVersion ) );
            var version = analysis.Validation.Version;
            session.ShowPdfPage( session.Project.PdfPage + 1 );
            session.Touch();
            Check( analysis.StateFor( session ).Phase == ValidationPhase.Current && analysis.Validation.Version == version );

            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            session.UpdateDraft( buffer, "<html" );
            session.ChangeValidationProfile( session.Project.Profile with
            {
                AllowedElements = ValidationProfile.Set( session.Project.Profile.AllowedElements.Where( name => name != "p" ) )
            } );
            var draft = analysis.StateFor( session );
            Check( draft.Phase == ValidationPhase.Drafts && draft.PendingDrafts == 1 && draft.InvalidDrafts == 1 && draft.ProfileChanged && !draft.ContentChanged );
            session.UpdateDraft( buffer, source );
            Check( analysis.StateFor( session ).Phase == ValidationPhase.Stale );
            session.ChangeValidationProfile( session.Project.Profile with
            {
                AllowedElements = null!
            } );
            Check( await analysis.PrepareAsync( session.Project, session.ChangeVersion ) );
            Check( analysis.StateFor( session ).Phase == ValidationPhase.Failed && analysis.Validation.Counts == default );
        } );

        await Test( "Validation currency detects same-instance DOM resource metadata and provenance changes and rejects old finding identities",
            async () =>
        {
            var project = new ReviewProject
            {
                After = await Sample( "revision.epub" )
            };
            var session = new EditingSession( project );
            var analysis = new ReviewAnalysis( _ => [ new( "Issues", "Test rule", "Finding", "book.xhtml", "Warning" ) ] );
            Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
            var finding = analysis.Validation.Issues.Single();
            Check( analysis.IsFindingCurrent( project, finding ) );
            Check( !analysis.IsFindingCurrent( project, finding with
            {
            } ) );

            var book = project.After!;
            var document = book.Documents[ 0 ];
            var originalRevision = document.Revision;
            var paragraph = document.Dom.Body!.QuerySelector( "p" )!;
            paragraph.TextContent += " committed edit";
            Check( document.Dirty && document.Revision != originalRevision );
            var serialized = document.Serialize();
            Check( serialized.Contains( " committed edit" ) && ReferenceEquals( serialized, document.Serialize() ) );
            paragraph.SetAttribute( "data-currency-probe", "changed" );
            Check( document.Serialize().Contains( "data-currency-probe" ) );
            session.Touch();
            var state = analysis.StateFor( session );
            Check( state.Phase == ValidationPhase.Stale && state.ContentChanged && !state.ProfileChanged && !analysis.IsFindingCurrent( project, finding ) );
            var report = state.Check.Report!.Export( "test", session.ChangeVersion, state.ContentChanged, state.ProfileChanged, session.Buffers );
            Check( report.AtExport.CommittedResultsStale && report.AtExport.ContentChanged && !report.AtExport.HasUnvalidatedDrafts );

            Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
            book.Resources[ "extra.bin" ] = [ 1, 2, 3 ];
            Check( !analysis.IsContentCurrent( project ) );
            Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
            book.Resources[ "extra.bin" ] = [ 1, 2, 3 ];
            Check( analysis.IsContentCurrent( project ) );
            book.ReplaceMetadata( [] );
            Check( !analysis.IsContentCurrent( project ) );
            Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
            session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
            Check( !analysis.IsContentCurrent( project ) && analysis.StateFor( session ).ContentChanged );
        } );
    }
}
