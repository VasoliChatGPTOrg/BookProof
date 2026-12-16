using Vipl.BookProof.Core;

namespace Vipl.BookProof.ReviewEngine.Tests;

// #656 moves the analysis currency and overlapping draft tests from CoreSuite.ValidationState.
internal sealed partial class ReviewEngineSuite
{
    private async Task ValidationStateChecks()
    {
        await Test( "Draft review analyzes a private valid snapshot without changing committed analysis or books",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Original, await LoadSourceSample( "revision.epub" ) );
                session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub" ) );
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
                Check( buffer is { Draft: "<html", Error: not null } );
            } );

        // #648 extends the private snapshot contract from #10 (0bd20d72). A second
        // view must not cancel its peer. Reset and newer drafts still retire both
        // an active snapshot and any stale request waiting to use the same worker.
        await Test( "Independent draft previews share a worker and discard only superseded inputs", ConcurrentDraftPreviews );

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
                var check = new ValidationCheck( version: 3, findings: Findings() );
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
                Check( new ValidationCheck( failure: "Inspector failed" ).BlocksExport( new()
                {
                    BlockExportOnErrors = false
                } ) );
                var extended = check.Issues.Add( rows[ 0 ] );
                Check( extended.Length == 5 && check.Issues.Length == 4 && check.Counts.Errors == 2 && enumerations == 1 );
                return Task.CompletedTask;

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
            } );

        // Issue #470 (category/severity counters): validation counts its findings by the rule family that reported them
        // (links and IDs, CSS, notes, pages, package, markup and the audit against an original), so the ribbon counter and
        // the category filter name real rule families; a row without an internal rule is never counted as one of them.
        await Test( "Validation counts findings by the rule family that reported them and keeps the original audit separate",
            async () =>
            {
                const string body = "<p id='same'>One</p><p id='same' style='color:red'>Two</p><a href='#missing'>Link</a><p hidden='hidden'>Hidden</p>"
                                    + "<aside epub:type='footnote' id='lonely'><p>Unreferenced note</p></aside><span id='unlabelled' role='doc-pagebreak'></span>";
                var original = await Html( "<span id='old-page' role='doc-pagebreak' aria-label='1'></span><p>Text</p>" );
                var revision = await Html( body );
                var profile = new ValidationProfile
                {
                    Ruleset = EpubRuleset.Epub3
                };
                var findings = ReviewAnalysis.Inspect( new ReviewProject
                {
                    Before = original,
                    After = revision,
                    Profile = profile
                } ).ToArray();
                Check( FamilyOf( "Duplicate ID" ) == ValidationRuleFamily.LinksAndIds && FamilyOf( "Broken internal link" ) == ValidationRuleFamily.LinksAndIds
                    && FamilyOf( "Inline style" ) == ValidationRuleFamily.Css && FamilyOf( "Hidden content" ) == ValidationRuleFamily.Markup
                    && FamilyOf( "Unreferenced footnote" ) == ValidationRuleFamily.Notes && FamilyOf( "Page label missing" ) == ValidationRuleFamily.Pages
                    && FamilyOf( "EPUB package version" ) == ValidationRuleFamily.Package,
                    "A rule was counted in the wrong family: " + string.Join( "; ", findings.Select( row => row.Name + " = " + row.Family ) ) );
                Check( findings.Where( row => row.Category == InspectionRow.ChangeCategory ).All( row => row.Family == ValidationRuleFamily.OriginalAudit )
                       && findings.Any( row => row.Category == InspectionRow.ChangeCategory ) && findings.All( row => row.Family != ValidationRuleFamily.Other ),
                    "The original audit was not its own family, or an internal rule had no family" );

                var check = new ValidationCheck( version: 1, findings: findings );
                Check( check.FamilyCounts.Sum( count => count.Count ) == findings.Length && check.FamilyCounts.All( count => count.Count > 0 )
                    && check.FamilyCounts.Select( count => count.Family ).SequenceEqual( findings.Select( row => row.Family ).Distinct().Order() )
                    && check.FamilyCounts.All( count => count.Count == findings.Count( row => row.Family == count.Family ) ),
                    "The family counters did not count each listed family once in family order" );
                Check( new InspectionRow( InspectionRow.IssueCategory, "Manual inspection", "value", "book" ).Family == ValidationRuleFamily.Other
                       && new InspectionRow( InspectionRow.ChangeCategory, "Metadata", "value", "book", "Warning" ).Family == ValidationRuleFamily.OriginalAudit
                       && new ValidationCheck().FamilyCounts.IsEmpty && new ValidationCheck( failure: "Inspector failed" ).FamilyCounts.IsEmpty,
                    "A finding without an internal rule was given a rule family, or an empty validation counted a family" );
                return;
                ValidationRuleFamily FamilyOf( string rule ) => findings.First( row => row.Name == rule ).Family;
            } );

        await Test( "Validation phase prioritizes missing failed pending and invalid draft states without treating view changes as content edits",
            async () =>
            {
                var session = new EditingSession();
                var analysis = new ReviewAnalysis();
                Check( analysis.StateFor( session ).Phase == ValidationPhase.NoRevision );
                session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub" ) );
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
                Check( draft is { Phase: ValidationPhase.Drafts, PendingDrafts: 1, InvalidDrafts: 1, ProfileChanged: true, ContentChanged: false } );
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
                    After = await LoadSourceSample( "revision.epub" )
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
                Check( state is { Phase: ValidationPhase.Stale, ContentChanged: true, ProfileChanged: false } && !analysis.IsFindingCurrent( project, finding ) );
                var report = state.Check.Report!.Export( "test", session.ChangeVersion, state.ContentChanged, state.ProfileChanged, session.Buffers );
                Check( report.AtExport is { CommittedResultsStale: true, ContentChanged: true, HasUnvalidatedDrafts: false } );

                Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
                book.Resources[ "extra.bin" ] = [ 1, 2, 3 ];
                Check( !analysis.IsContentCurrent( project ) );
                Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
                book.Resources[ "extra.bin" ] = [ 1, 2, 3 ];
                Check( analysis.IsContentCurrent( project ) );
                book.ReplaceMetadata( [] );
                Check( !analysis.IsContentCurrent( project ) );
                Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
                session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub" ) );
                Check( !analysis.IsContentCurrent( project ) && analysis.StateFor( session ).ContentChanged );
            } );
    }

    private static async Task ConcurrentDraftPreviews()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub" ) );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var original = buffer.Draft;
        session.UpdateDraft( buffer, original.Replace( "universal", "updated", StringComparison.Ordinal ) );
        await Overlap();
        await Overlap( _ => session.UpdateDraft( buffer, original.Replace( "universal", "latest", StringComparison.Ordinal ) ) );
        await Overlap( worker => worker.Clear() );
        return;

        async Task Overlap( Action<ReviewAnalysis>? invalidate = null )
        {
            var timeout = TimeSpan.FromSeconds( 30 );
            var started = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            using var release = new ManualResetEventSlim();
            var inspections = 0;
            using var analysis = new ReviewAnalysis( _ =>
            {
                inspections ++;
                started.TrySetResult();
                return release.Wait( timeout ) ? [] : throw new TimeoutException();
            } );
            var first = analysis.PreviewDraftsAsync( session );
            Task<DraftReview?> second;
            try
            {
                await started.Task.WaitAsync( timeout );
                second = analysis.PreviewDraftsAsync( session );
                invalidate?.Invoke( analysis );
            }
            finally
            {
                release.Set();
            }

            var results = await Task.WhenAll( first, second ).WaitAsync( timeout );
            var current = invalidate is null;
            Check( inspections == ( current ? 2 : 1 ) );
            Check( results.All( result => current ? result?.Validation.Version == session.ChangeVersion : result is null ) );
        }
    }
}
