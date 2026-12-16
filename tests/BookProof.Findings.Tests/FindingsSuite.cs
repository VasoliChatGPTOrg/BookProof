using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Findings.Tests;

internal sealed partial class FindingsSuite : BookFixtureSuite
{
    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ) );

    internal async Task<int> RunAsync()
    {
        await CultureIndependenceChecks();
        await ReportChecks();
        await AccessibilityAuditChecks();
        // #681, #648 and 0ef5d224. GuiSuite.FileCommands keeps the keyboard, Code selection and no-write checks.
        await Test( "Blocked writes follow the original draft error only while its session and revision survive", FollowBlockedWrite );
        await Test( "Audit navigation stops when a different session takes over the selected document", FollowAudit );

        // Issue #602 (typed finding identity, source and scope, category/severity, stable anchor, input revision/draft version):
        // validation, proofing and the accessibility audit keep their own evidence, but every finding answers the same questions,
        // and no two runs share an identity, so an outdated finding can never pass for a current one.
        await Test( "Findings registry results give every finding a typed identity source scope category severity anchor and input version",
            async () =>
            {
                var session = await RegistrySession();
                var registry = new FindingsRegistry();
                var input = FindingsInput.Of( session );
                Check( ReferenceEquals( input.Revision, session.Project.After ) && input.DraftVersion == session.ChangeVersion && ReferenceEquals( input.Context, session ) );

                var located = new InspectionRow( InspectionRow.IssueCategory, "Duplicate ID", "twice", "book.xhtml", InspectionRow.ErrorSeverity )
                {
                    Source = new( BookSide.Revision, "book.xhtml", "<p id='twice'/>", 3, 9, 1, 4 )
                };
                var bookWide = new InspectionRow( InspectionRow.IssueCategory, "Package", "no nav", "book", InspectionRow.WarningSeverity );
                var validationRun = registry.Begin( FindingSource.Validation, input );
                var validation = FindingsSnapshot.ForValidation( validationRun, new( version: input.DraftVersion, findings: [ located, bookWide ] ) );
                Check( registry.Publish( validation ) && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Completed );
                var exact = ( ValidationFinding ) validation.Findings[ 0 ];
                Check( exact is { Severity: FindingLevel.Error, Scope: FindingScope.Range, Source: FindingSource.Validation, Message: "twice" }
                    && exact.Anchor == new FindingAnchor( BookSide.Revision, "book.xhtml", 3, 9 ) && ReferenceEquals( exact.Row, located )
                    && exact.Category.Equals( located.Family ),
                    "A validation finding did not keep its anchor, severity and rule family" );
                Check( validation.Findings[ 1 ] is { Scope: FindingScope.Book, Severity: FindingLevel.Warning } && validation.Counts == new FindingCounts( 1, 1, 0 ) );

                var proofingRun = registry.Begin( FindingSource.Proofing, input );
                var typo = new ProofingDiagnostic( "book.xhtml", new( 5, 2 ), "ﬀ", Suggestion: new( 5, 2, "ﬀ", "ff", "ligature" ) );
                var proofing = FindingsSnapshot.ForProofing( proofingRun, [ typo ], [ ( typo with
                {
                    Range = new( 9, 2 )
                }, FindingResolution.Ignored ) ] );
                Check( proofing.Findings is [ ProofingFinding { Correctable: true, Resolution: FindingResolution.Open, Severity: FindingLevel.Suggestion }, ProofingFinding { Resolution: FindingResolution.Ignored } ]
                    && proofing.Findings[ 0 ].Category.Equals( ProofingDiagnosticKind.Typography ) && proofing.Open.Length == 1,
                    "A proofing result did not keep its open and resolved findings" );

                var ( audit, accessibility ) = ImageAudit( registry, input );
                Check( accessibility.Findings is [ AccessibilityAuditFinding { Severity: FindingLevel.Error, Correctable: false, Scope: FindingScope.Range } found ] && ReferenceEquals( found.Audit, audit ) );

                FindingId[] ids = [ .. validation.Findings.Concat( proofing.Findings ).Concat( accessibility.Findings ).Select( finding => finding.Id ) ];
                Check( ids.Distinct().Count() == ids.Length && validationRun.Number != proofingRun.Number, "Two findings share an identity" );
            } );

        // Issue #602 (stale asynchronous work cannot overwrite current findings; cancelled runs): only the latest run of a
        // source publishes. A late older run, a cancelled run and a run over an older draft of the same revision all leave the
        // published result in place, and the run state says what happened to each.
        await Test( "Findings registry refuses late older cancelled and outdated runs and keeps the current findings",
            async () =>
            {
                var session = await RegistrySession();
                var registry = new FindingsRegistry();
                var changes = 0;
                registry.Changed += ( _, _ ) => changes ++;
                var older = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                var newer = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                Check( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Running );
                var current = Validated( newer, "newer" );
                Check( registry.Publish( current ) && changes == 1 );
                Check( !registry.Publish( Validated( older, "late older" ) ) && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current ),
                    "A late older run overwrote the newer findings" );

                var cancelled = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                registry.Cancel( cancelled );
                Check( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Cancelled && !registry.Publish( Validated( cancelled, "cancelled" ) )
                    && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current ) && changes == 1,
                    "A cancelled run published its findings" );
                // A newer run that was cancelled does not let the older one it superseded publish either.
                var first = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                registry.Cancel( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ) );
                Check( !registry.Publish( Validated( first, "superseded" ) ) && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current ) );

                var outdated = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) with
                {
                    DraftVersion = current.Input.DraftVersion - 1
                } );
                Check( !registry.Publish( Validated( outdated, "outdated" ) ) && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Superseded,
                    "A run over an older draft version replaced the findings of a newer one" );
                // Some providers fail before finishing a snapshot, so only their run state should change.
                var interrupted = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                registry.Fail( interrupted );
                registry.Cancel( interrupted );
                Check( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Failed &&
                       !registry.Publish( Validated( interrupted, "late completion after failure" ) ) && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current ) && changes == 1,
                    "A run that failed before publishing changed the last result or was later marked cancelled" );
                var failed = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                // Issue #602 (failed result capability): partial rows can be kept as evidence but are not current or actionable.
                var failure = Validated( failed, "partial finding" ) with
                {
                    Failure = "Inspector failed"
                };
                Check( registry.Publish( failure ) && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Failed
                    && failure.Counts == default && registry.Counts( session ) == default, "A failed run was counted as a result" );
                var partial = failure.Findings.Single();
                Check( ReferenceEquals( registry.Current( session, FindingSource.Validation ), failure ) && failure.Open.IsEmpty &&
                    !registry.IsCurrent( session, failure ) && !registry.IsCurrent( session, partial ) &&
                    registry.Refusal( session, partial, new( BookSide.Revision, false ), FindingAction.Ignore ) == FindingRefusal.Stale &&
                    !registry.Revise( failure, failure.Resolve( [ partial.Id ], FindingResolution.Ignored ) ),
                    "A failed run exposed an actionable finding or lost its failure evidence" );
            } );

        // Issue #602 (stale completion): edits to the inputs invalidate a run before another run starts. Validation
        // depends on both committed books and the profile, while uncommitted draft edits do not invalidate it.
        await Test( "Findings registry refuses a scan of an older draft book or validation profile without a newer run",
            async () =>
            {
                var session = await RegistrySession();
                var registry = new FindingsRegistry();
                var input = FindingsInput.Of( session );
                var publishedProofing = FindingsSnapshot.ForProofing( registry.Begin( FindingSource.Proofing, input ),
                    [ new( "book.xhtml", new( 0, 1 ), "x", Suggestion: new( 0, 1, "x", "y", "spelling" ) ) ],
                    [] );
                Check( registry.Publish( publishedProofing ) );
                var proofing = registry.Begin( FindingSource.Proofing, input );
                var audit = registry.Begin( FindingSource.Accessibility, input );
                var validation = registry.Begin( FindingSource.Validation, input );

                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, "<html" );
                var committed = Validated( validation, "committed" );
                Check( !registry.Publish( FindingsSnapshot.ForProofing( proofing, [], [] ) ) );
                Check( !registry.Publish( FindingsSnapshot.ForAccessibility( audit, [] ) ) );
                Check( registry.RunState( session, FindingSource.Proofing ) == FindingsRunState.Superseded );
                Check( registry.RunState( session, FindingSource.Accessibility ) == FindingsRunState.Superseded );
                Check( registry.Publish( committed ), "Editing a draft prevented validation of the committed book" );
                // Issue #602: a changed draft makes existing proofing ranges stale while validation still describes the committed book.
                var finding = publishedProofing.Findings.Single();
                Check( !registry.IsCurrent( session, finding ) &&
                       registry.Refusal( session, finding, new( BookSide.Revision, false ), FindingAction.Correct ) == FindingRefusal.Stale &&
                       !registry.Revise( publishedProofing, publishedProofing.Resolve( [ finding.Id ], FindingResolution.Ignored ) ),
                    "The registry still allowed changes to a finding from before the new draft" );
                Check( registry.IsCurrent( session, committed ), "Editing a draft made committed validation unusable" );

                // Issue #470: comparison presentation does not change either book or the validation profile.
                var duringComparison = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                var comparison = session.Project.Options;
                session.ChangeComparisonOptions( comparison with
                {
                    IgnoreWhitespace = !comparison.IgnoreWhitespace
                } );
                var comparisonResult = Validated( duringComparison, "same committed inputs" );
                Check( registry.IsCurrent( session, committed ) && registry.Publish( comparisonResult ),
                    "Changing comparison settings invalidated committed validation" );

                buffer.Discard();
                var pending = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
                Check( !registry.Publish( Validated( pending, "previous book" ) ) );
                Check( ReferenceEquals( registry.Current( session, FindingSource.Validation ), comparisonResult ) );

                var beforeOriginal = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                session.SetBook( BookSide.Original, await Sample( "original.html" ) );
                Check( !registry.Publish( Validated( beforeOriginal, "without original" ) ), "Validation published after its original changed" );

                var beforeProfile = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                session.ChangeValidationProfile( session.Project.Profile with
                {
                    AllowInlineStyles = !session.Project.Profile.AllowInlineStyles
                } );
                Check( !registry.Publish( Validated( beforeProfile, "previous profile" ) ), "Validation published after its profile changed" );

                var beforeResource = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                session.Project.After!.Resources[ "new.txt" ] = [ ( byte ) 'a' ];
                Check( !registry.Publish( Validated( beforeResource, "previous resources" ) ), "Validation published after an in-place resource change" );
                Check( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Superseded &&
                       ReferenceEquals( registry.Current( session, FindingSource.Validation ), comparisonResult ),
                    "An outdated result replaced the last published validation" );
                var current = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
                Check( registry.Publish( Validated( current, "current book" ) ) );
            } );

        // Issue #602 (independent contexts and cancellation; shared counts and navigation): each session keeps its own results,
        // cancelling in one leaves the other, and the counts and previous/next that every consumer reads come from one place.
        await Test( "Findings registry keeps independent contexts and gives every consumer the same counts and navigation",
            async () =>
            {
                var first = await RegistrySession();
                var second = await RegistrySession();
                var registry = new FindingsRegistry();
                var published = Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( first ) ), "first" );
                Check( registry.Publish( published ) );
                var other = registry.Begin( FindingSource.Validation, FindingsInput.Of( second ) );
                registry.Cancel( other );
                Check( ReferenceEquals( registry.Current( first, FindingSource.Validation ), published ) && registry.Current( second, FindingSource.Validation ) is null
                    && registry.RunState( first, FindingSource.Validation ) == FindingsRunState.Completed,
                    "Cancelling one session's run touched another session" );

                var proofingRun = registry.Begin( FindingSource.Proofing, FindingsInput.Of( first ) );
                ProofingDiagnostic[] typos = [ new( "a.xhtml", new( 1, 1 ), "a" ),
                    new( "a.xhtml", new( 4, 1 ), "b" ),
                    new( "a.xhtml", new( 8, 1 ), "c" ) ];
                var proofing = FindingsSnapshot.ForProofing( proofingRun, typos, [] );
                Check( registry.Publish( proofing ) && registry.Counts( first ) == new FindingCounts( 1, 0, 3 ) && registry.Counts( first, FindingSource.Proofing ) == new FindingCounts( 0, 0, 3 )
                    && registry.Counts( second ) == default,
                    "The registry did not count the open findings of each source and context" );
                var resolved = proofing.Resolve( [ proofing.Findings[ 1 ].Id ], FindingResolution.Ignored );
                Check( registry.Revise( proofing, resolved ) && registry.Counts( first, FindingSource.Proofing ) == new FindingCounts( 0, 0, 2 ) );
                // Issue #602 (shared counts): open totals agree while resolved findings stay in the snapshot for review.
                Check( resolved.Counts == registry.Counts( first, FindingSource.Proofing ) && resolved.Findings.Length == 3 );
                Check( !registry.Revise( proofing, proofing.Resolve( [ proofing.Findings[ 0 ].Id ], FindingResolution.Accepted ) ),
                    "A decision about a replaced snapshot was recorded" );
                // Previous and next skip the resolved finding, wrap at either end and start at an end without a selection.
                Check( FindingNavigation.Step( 3, - 1, 1, Open ) == 0 && FindingNavigation.Step( 3, - 1, - 1, Open ) == 2 && FindingNavigation.Step( 3, 0, 1, Open ) == 2
                    && FindingNavigation.Step( 3, 2, 1, Open ) == 0 && FindingNavigation.Step( 3, 0, - 1, Open ) == 2 && FindingNavigation.Step( 0, - 1, 1, Open ) is null
                    && FindingNavigation.Step( 3, 0, 1, _ => false ) is null,
                    "Finding navigation did not skip resolved findings or wrap" );
                var accepted = resolved.Resolve( [ resolved.Findings[ 0 ].Id ], FindingResolution.Accepted );
                Check( registry.Revise( resolved, accepted ) && accepted.Counts == new FindingCounts( 0, 0, 1 ) &&
                    registry.Counts( first ) == new FindingCounts( 1, 0, 1 ) && accepted.Findings.Length == 3 );

                // Issue #602 (stable finding identity and anchor): revising a run may record decisions without changing evidence.
                var relocated = accepted.Findings[ 2 ] with
                {
                    Anchor = new( BookSide.Revision, "other.xhtml", 0, 1 ),
                    Resolution = FindingResolution.Accepted
                };
                var replaced = accepted with
                {
                    Findings = accepted.Findings.SetItem( 2, relocated )
                };
                var reordered = accepted with
                {
                    Findings = [ .. accepted.Findings.Reverse() ]
                };
                Check( !registry.Revise( accepted, replaced ) && !registry.Revise( accepted, reordered ) && !registry.Revise( accepted, resolved ) &&
                    ReferenceEquals( registry.Current( first, FindingSource.Proofing ), accepted ) && registry.IsCurrent( first, accepted.Findings[ 2 ] ),
                    "A resolution changed a finding's anchor or order, reopened a resolved row, or disturbed the published result" );
                var uninitialized = accepted with
                {
                    Findings = default
                };
                var missingRow = accepted with
                {
                    Findings = accepted.Findings.SetItem( 2, null! )
                };
                Check( !registry.Revise( accepted, uninitialized ) && !registry.Revise( accepted, missingRow ) &&
                    ReferenceEquals( registry.Current( first, FindingSource.Proofing ), accepted ),
                    "A resolution without all of the published rows was accepted or replaced the snapshot" );

                registry.Withdraw( first, FindingSource.Proofing );
                Check( registry.Current( first, FindingSource.Proofing ) is null && registry.Counts( first ) == new FindingCounts( 1, 0, 0 ) );
                return;

                bool Open( int index ) => resolved.Findings[ index ].Resolution == FindingResolution.Open;
            } );

        // Issue #602 (typed identity and context ownership): a finding ID and its evidence belong to one source and run.
        await Test( "Foreign, duplicated or wrongly typed findings cannot replace a registry result",
            async () =>
            {
                var session = await RegistrySession();
                var input = FindingsInput.Of( session );
                var active = new FindingsRegistry();
                var other = new FindingsRegistry();
                var issue = new ProofingDiagnostic( "book.xhtml", new( 0, 1 ), "x", Suggestion: new( 0, 1, "x", "y", "spelling" ) );
                var current = FindingsSnapshot.ForProofing( active.Begin( FindingSource.Proofing, input ), [ issue ], [] );
                var foreign = FindingsSnapshot.ForProofing( other.Begin( FindingSource.Proofing, input ), [ issue ], [] );
                Check( active.Publish( current ) && other.Publish( foreign ) );
                Check( current.Findings[ 0 ].Id != foreign.Findings[ 0 ].Id && !active.IsCurrent( session, foreign.Findings[ 0 ] ) &&
                       active.Refusal( session, foreign.Findings[ 0 ], new( BookSide.Revision, false ), FindingAction.Correct ) == FindingRefusal.Stale,
                    "A foreign finding was mistaken for a current finding and could be corrected" );

                var nextRun = active.Begin( FindingSource.Proofing, input );
                var next = FindingsSnapshot.ForProofing( nextRun, [ issue, new( "book.xhtml", new( 2, 1 ), "z" ) ], [] );
                var validationRow = new InspectionRow( InspectionRow.IssueCategory, "Rule", "wrong source", "book", InspectionRow.ErrorSeverity );
                var changes = 0;
                active.Changed += ( _, _ ) => changes ++;

                Check( !active.Publish( next with
                {
                    Findings = next.Findings.SetItem( 1, foreign.Findings[ 0 ] )
                } )
                    && !active.Publish( next with
                    {
                        Findings = next.Findings.SetItem( 1, next.Findings[ 0 ] )
                    } )
                    && !active.Publish( next with
                    {
                        Findings = default
                    } )
                    && !active.Publish( next with
                    {
                        Findings = next.Findings.SetItem( 1, new ValidationFinding( nextRun.Id( 1 ), validationRow ) )
                    } )
                    && ReferenceEquals( active.Current( session, FindingSource.Proofing ), current )
                    && active.RunState( session, FindingSource.Proofing ) == FindingsRunState.Running
                    && changes == 0,
                    "Invalid finding identities disturbed the running check or previous result" );
                Check( active.Publish( next ) && changes == 1 && active.IsCurrent( session, next.Findings[ 1 ] ),
                    "The same run could not publish its valid result" );
            } );

        // Issue #602 (corrections target the editable canonical session only; read-only behavior): the read-only original,
        // the PDF, a resolved finding, a finding of an outdated result and a finding that only reports a problem each refuse a
        // correction with their own reason; an ignore needs no suggestion. Issue #602 (invalid drafts are kept): registering
        // results reads the session and never touches its valid or invalid drafts.
        await Test( "Findings registry refuses corrections from the read-only original outdated results and resolved findings and keeps invalid drafts",
            async () =>
            {
                var session = await RegistrySession();
                var source = session.Project.After!.GetDocumentSource( "book.xhtml" );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, "<html" );
                var registry = new FindingsRegistry();
                var old = registry.Begin( FindingSource.Proofing, FindingsInput.Of( session ) );
                var typo = new ProofingDiagnostic( "book.xhtml", new( 0, 1 ), "x", Suggestion: new( 0, 1, "x", "y", "spelling" ) );
                var plain = new ProofingDiagnostic( "book.xhtml", new( 2, 1 ), "z" );
                var outdated = FindingsSnapshot.ForProofing( old, [ typo ], [] );
                Check( registry.Publish( outdated ) );
                var run = registry.Begin( FindingSource.Proofing, FindingsInput.Of( session ) );
                var results = FindingsSnapshot.ForProofing( run, [ typo, plain ], [] );
                Check( registry.Publish( results ) && run.Input.DraftVersion == session.ChangeVersion );
                FindingTarget revision = new( BookSide.Revision, false ), original = new( BookSide.Original, false ), pdf = new( BookSide.Revision, true );
                var correctable = results.Findings[ 0 ];
                Check( registry.Refusal( session, correctable, revision, FindingAction.Correct ) is null
                    && registry.Refusal( session, correctable, original, FindingAction.Correct ) == FindingRefusal.ReadOnly
                    && registry.Refusal( session, correctable, original, FindingAction.Ignore ) == FindingRefusal.ReadOnly
                    && registry.Refusal( session, correctable, pdf, FindingAction.Correct ) == FindingRefusal.ReadOnly,
                    "A correction was offered from the read-only original or the PDF" );
                Check( registry.Refusal( session, outdated.Findings[ 0 ], revision, FindingAction.Correct ) == FindingRefusal.Stale
                    && registry.Refusal( session, results.Findings[ 1 ], revision, FindingAction.Correct ) == FindingRefusal.NotCorrectable
                    && registry.Refusal( session, results.Findings[ 1 ], revision, FindingAction.Ignore ) is null );
                // Issue #602: matching a live row ID never authorizes evidence for a different source range.
                var moved = new ProofingFinding( correctable.Id, plain );
                Check( registry.IsCurrent( session, correctable ) && !registry.IsCurrent( session, moved ) &&
                       registry.Refusal( session, moved, revision, FindingAction.Correct ) == FindingRefusal.Stale,
                    "A different range could use the identity of a current finding" );
                // Saving a project ignore rule marks the session changed without changing its revision.
                session.Touch();
                var ignored = results.Resolve( [ correctable.Id ], FindingResolution.Ignored );
                Check( registry.Revise( results, ignored ) && registry.Refusal( session, ignored.Findings[ 0 ], revision, FindingAction.Ignore ) == FindingRefusal.Resolved );
                // Issue #602: a caller holding a row from before an ignore must still see the published resolution.
                Check( registry.Refusal( session, correctable, revision, FindingAction.Correct ) == FindingRefusal.Resolved
                    && registry.Refusal( session, correctable, revision, FindingAction.Ignore ) == FindingRefusal.Resolved
                    && registry.Refusal( session, results.Findings[ 1 ], revision, FindingAction.Ignore ) is null,
                    "The registry offered an action on a resolved finding or blocked a different open finding" );
                var audited = new InspectionRow( InspectionRow.ChangeCategory, "Page marker removed", "7", "original.xhtml", InspectionRow.WarningSeverity )
                {
                    Source = new( BookSide.Original, "original.xhtml", "<span/>", 0, 7 )
                };
                var validation = FindingsSnapshot.ForValidation( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), new( findings: [ audited ] ) );
                Check( registry.Publish( validation ) && registry.Refusal( session, validation.Findings[ 0 ], revision, FindingAction.Ignore ) == FindingRefusal.ReadOnly,
                    "A finding anchored in the read-only original was offered for change" );
                Check( buffer is { Draft: "<html", Error: not null, Modified: true } && session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
                    "Registering findings changed the invalid draft or the committed revision" );

                // Issue #602: published rows cannot be acted on after an in-place revision change, even before the next scan.
                session.Project.After!.Resources[ "replacement.txt" ] = [ ( byte ) 'a' ];
                var open = ignored.Findings[ 1 ];
                Check( !registry.IsCurrent( session, open ) && registry.Refusal( session, open, revision, FindingAction.Ignore ) == FindingRefusal.Stale &&
                       !registry.Revise( ignored, ignored.Resolve( [ open.Id ], FindingResolution.Ignored ) ) &&
                       ReferenceEquals( registry.Current( session, FindingSource.Proofing ), ignored ),
                    "The registry allowed a finding from the previous revision to be changed" );
            } );
        // #602 and #468 (27144522). The dialog and Review need one spine-ordered audit, including
        // valid drafts, explicit omissions and the exact range of the draft image.
        await Test( "Accessibility uses live spine order and reports excluded drafts without reading auxiliary text", AuditSpine );
        // #602 (e50021ee). Losing the host or cancelling at the publication boundary must keep the last audit.
        await Test( "A retired or cancelled accessibility audit preserves the previous result", RetiredAudit );
        // #602 (e50021ee). A publication callback can replace the result before it reaches a dialog.
        await Test( "An audit replaced during publication cannot supply the dialog", ReplacedAudit );
        // #602: a selection containing only IDs from another run must not signal a resolution or displace the live snapshot.
        await Test( "A superseded finding ID cannot publish a no-op correction", StaleResolution );
        // #602: pause the real inspector until a newer run has published, then deliver the old answer last.
        await Test( "An analysis that loses publication cannot complete the refresh", SupersededValidation );
        // #470 and #602 (6f38d342). A listener can publish a newer validation while the original
        // result is being announced. The older empty check cannot refresh the ribbon or table.
        await Test( "A validation replaced during publication cannot refresh the workspace", ReplacedValidation );
        // #470 and #602 (6f38d342). A failure is visible to the host but never counts as a clean
        // result or serves as the next refresh's cached success.
        await Test( "A current validation failure is shown and a later refresh retries the inspector", FailedValidation );
        // #602: an ordinary refresh keeps the selection, a forced check replaces it and a cancelled check preserves it.
        await Test( "Validation refresh keeps the same rows only for the same completed check", RefreshValidation );
        // #602: the Problems table filters both providers but never borrows rows or selection from another session.
        await Test( "Listed problems keep provider order filters and selection inside one context", ListedProblems );
        // #648 and #634: only the latest valid draft can update the validation status, with no committed edit.
        await Test( "Draft review replaces delayed analysis and clears stale results on invalid input", DraftReviewChanges );
        // #648: the worker can finish after the document scope closes and a new view adopts the same session.
        await Test( "Closing a draft review during inspection keeps its result out of the new view", RetiredDraftReview );
        // #645 and #602: workers and snapshots belong to one workspace, including when the host supplies the worker.
        await Test( "Findings composition isolates workspaces and respects a supplied analysis worker", WorkspaceServices );
        // #646 and #470: preserve every stable ID and its target family, including the distinct reset command.
        await Test( "Validation commands map exactly to the selectable problem families in order", CategoryCommands );
        await FilterCommandChecks();
        // #646 and #470 (914ca121). Keep both placements on one live cancellation rule,
        // and never use the built-in validator to claim a successful EPUBCheck.
        await Test( "Validation run controls reject an absent EPUBCheck and cancel only an active check", ValidationRunControls );
        // #646 and #470. A supplied provider owns the asynchronous result and only its own workspace.
        await Test( "EPUBCheck waits for the bound provider without affecting an independent workspace", SuppliedEpubCheck );
        // #646 and #632 (3b1c0de4). An existing cancel binding must roll back the provider command too.
        await Test( "A validation command collision preserves the prior handler and removes the partial group", ValidationRunCollision );
        // #646 and #470 (ad637116, 2de9b417). A newer publication cannot authorize the previous run's rows.
        await Test( "Previous and Next follow the displayed check and refuse replaced runs before selection changes", NavigationCommands );
        // #646 and #632 (3b1c0de4). Neither direction may leak into another registration on collision.
        await Test( "A duplicate Next handler preserves the original binding and rolls back Previous", NavigationCollision );
        // #602: filtering preserves the exact occurrence, including when another item has identical validation evidence.
        await Test( "Problem selection and stepping distinguish equal evidence and new checks", RepeatedRows );
        // #602 and #470: filters on a shared result belong to the project, base workspace and optional custom workspace.
        await Test( "Problem filters stay independent across projects and custom workspaces", WorkspaceFilters );
        // #602 and #464: search applies to localized rows after scope and severity, without changing the saved query.
        await Test( "Problem search trims only the query and preserves the published audit identity", FilteredSearch );
        await Test( "Validation presentation distinguishes every phase while retaining committed counts scope and pending draft details", ValidationPresentation );
        return Complete();
    }

    private static Task WorkspaceFilters()
    {
        var history = new ProblemFilterHistory();
        var state = new WorkspaceState
        {
            Mode = WorkMode.Edit,
            Workspace = WorkspaceKind.Review
        };
        var other = new WorkspaceState
        {
            Mode = WorkMode.Edit,
            Workspace = WorkspaceKind.Review
        };
        var review = new ProblemFilters( FindingLevel.Error, ValidationRuleFamily.Css, false, "  chapter  " );
        var audit = new ProblemFilters( null, null, true, "слика" );
        var notes = new ProblemFilters( FindingLevel.Warning, ValidationRuleFamily.Notes, false, null );
        var empty = new ProblemFilters();

        Check( history.SwitchTo( state, null, empty ) is null );
        Check( history.SwitchTo( state, null, review ) is null );
        Check( history.SwitchTo( state, "first", review ) == empty );
        Check( history.SwitchTo( state, "second", audit ) == empty );
        Check( history.SwitchTo( state, "first", notes ) == audit );
        Check( history.SwitchTo( other, "first", audit ) == empty );
        Check( history.SwitchTo( state, "second", review ) == notes );
        state.Workspace = WorkspaceKind.Structure;
        Check( history.SwitchTo( state, null, notes ) == empty );
        state.Workspace = WorkspaceKind.Review;
        Check( history.SwitchTo( state, null, audit ) == review );
        Check( history.SwitchTo( other, "first", review ) == review );
        return Task.CompletedTask;
    }

    private static async Task FilteredSearch()
    {
        var registry = new FindingsRegistry();
        var input = FindingsInput.Of( await RegistrySession() );
        var validation = Validated( registry.Begin( FindingSource.Validation, input ), "rule" );
        var ( _, accessibility ) = ImageAudit( registry, input );
        Check( registry.Publish( validation ) && registry.Publish( accessibility ) );
        var results = new ProblemFindings( validation, accessibility );
        var filters = new ProblemFilters( FindingLevel.Error, null, true, "  слика  " );
        var audit = accessibility.Findings.Single();
        var calls = 0;
        var rows = filters.Apply( results, Matches );
        Check( calls == 1 && ReferenceEquals( rows.Items.Single(), audit ) && filters.Search == "  слика  " );
        Check( ( filters with
        {
            Severity = FindingLevel.Warning
        } ).Apply( results, Matches ).Items.IsEmpty );
        Check( ( filters with
        {
            Search = "  "
        } ).Apply( results, Matches ).Items.Single() == audit && calls == 1 );
        return;

        bool Matches( Finding finding, string query )
        {
            calls ++;
            return ReferenceEquals( finding, audit ) && query == "слика";
        }
    }

    private static readonly TimeSpan InspectionTimeout = TimeSpan.FromSeconds( 30 );

    private static async Task SupersededValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        using var release = new ManualResetEventSlim();
        using var analysis = new ReviewAnalysis( _ => release.Wait( InspectionTimeout ) ? [] : throw new TimeoutException() );
        var pending = registry.PrepareValidationAsync( analysis, session, true );
        var run = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var winner = Validated( run, "updated report" );
        var published = registry.Publish( winner );
        release.Set();
        var completed = await pending;

        Check( published && analysis.ValidationRuns == 1 );
        Check( !completed, "A superseded analysis reported success after the registry refused its result" );
        Check( ReferenceEquals( winner, registry.Current( session, FindingSource.Validation ) ) );
        Check( await registry.PrepareValidationAsync( analysis, session, false ) );
        Check( analysis.ValidationRuns == 2 && registry.Current( session, FindingSource.Validation ) is { Findings.IsEmpty: true } );
    }

    private static async Task ReplacedValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        using var analysis = new ReviewAnalysis( _ => [] );
        registry.Changed += Replace;
        Check( !await registry.PrepareValidationAsync( analysis, session, true ) );
        Check( analysis.Validation.Issues.IsEmpty && registry.Counts( session, FindingSource.Validation ).Errors == 1 );
        Check( await registry.PrepareValidationAsync( analysis, session, false ) );
        Check( analysis.ValidationRuns == 2 && registry.Counts( session ) == default );
        return;

        void Replace( EditingSession context, FindingSource source )
        {
            registry.Changed -= Replace;
            var run = registry.Begin( source, FindingsInput.Of( context ) );
            Check( registry.Publish( Validated( run, "replacement" ) ) );
        }
    }

    private static async Task FailedValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var attempts = 0;
        using var analysis = new ReviewAnalysis( _ => ++ attempts == 1 ? throw new InvalidOperationException( "inspection failed" ) : [] );
        Check( await registry.PrepareValidationAsync( analysis, session, true ) );
        Check( registry.Current( session, FindingSource.Validation ) is { Failure: "inspection failed" } );
        Check( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Failed );
        Check( await registry.PrepareValidationAsync( analysis, session, false ) );
        Check( attempts == 2 && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Completed );
    }

    private static async Task RefreshValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        using var analysis = new ReviewAnalysis( _ => [ new( InspectionRow.IssueCategory, "Rule", "detail", "book", InspectionRow.ErrorSeverity ) ] );
        var changes = 0;
        registry.Changed += ( _, _ ) => changes ++;
        Check( await registry.PrepareValidationAsync( analysis, session, false ) );
        var initial = registry.Current( session, FindingSource.Validation );
        Check( initial is { Findings.Length: 1 } );
        Check( await registry.PrepareValidationAsync( analysis, session, false ) );
        Check( changes == 1 && analysis.ValidationRuns == 1 && ReferenceEquals( initial, registry.Current( session, FindingSource.Validation ) ) );

        Check( await registry.PrepareValidationAsync( analysis, session, true ) );
        var updated = registry.Current( session, FindingSource.Validation );
        Check( changes == 2 && analysis.ValidationRuns == 2 && !ReferenceEquals( initial, updated ) );
        Check( !registry.IsCurrent( session, initial!.Findings[ 0 ] ) && registry.IsCurrent( session, updated!.Findings[ 0 ] ) );

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var cancelled = registry.PrepareValidationAsync( analysis, session, true, cancellation.Token );
        try
        {
            await cancelled;
        }
        catch ( OperationCanceledException ) when ( cancelled.IsCanceled )
        {
            Check( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Cancelled );
        }
        Check( cancelled.IsCanceled && changes == 2 && ReferenceEquals( updated, registry.Current( session, FindingSource.Validation ) ) );
    }

    private static ( AccessibilityFinding Audit, FindingsSnapshot Snapshot ) ImageAudit( FindingsRegistry registry, FindingsInput input )
    {
        var audit = new AccessibilityFinding( AccessibilityRule.ImageWithoutAlternative, AccessibilitySeverity.Error, "book.xhtml", 12, 20, "<img src='a.png'>" );
        return ( audit, FindingsSnapshot.ForAccessibility( registry.Begin( FindingSource.Accessibility, input ), [ audit ] ) );
    }

    private static async Task CategoryCommands()
    {
        string[] expected = [
            "problem-category-all", "problem-category-links-ids", "problem-category-css", "problem-category-notes",
            "problem-category-pages", "problem-category-package", "problem-category-markup", "problem-category-original-audit"
        ];
        Check( ValidationCategoryCommands.Ids.SequenceEqual( expected ) );
        var families = Enum.GetValues<ValidationRuleFamily>().Where( family => family != ValidationRuleFamily.Other ).ToArray();
        Check( ValidationCategoryCommands.Families.SequenceEqual( families ) && expected.Length == families.Length + 1 );
        Check( ValidationCategoryCommands.TryFind( expected[ 0 ], out var all ) && all is null );
        Check( !ValidationCategoryCommands.TryFind( "problem-category-css-extra", out _ ) );
        Check( !ValidationCategoryCommands.TryFind( "problem-category-", out _ ) );

        var session = await RegistrySession();
        var run = new FindingsRegistry().Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var audit = new InspectionRow( InspectionRow.ChangeCategory, "Audit", "changed", "book.xhtml" );
        var other = new InspectionRow( InspectionRow.IssueCategory, "External", "external", "book.xhtml" );
        var validation = FindingsSnapshot.ForValidation( run, new( version: run.Input.DraftVersion, findings: [ audit, other ] ) );
        var problems = new ProblemFindings( validation, null );
        Check( problems.Listed( null, all, false, null ).Count() == 2 );
        for ( var index = 0; index < families.Length; index ++ )
        {
            Check( ValidationCategoryCommands.TryFind( expected[ index + 1 ], out var selected ) && selected == families[ index ] );
            var listed = problems.Listed( null, selected, false, null ).OfType<ValidationFinding>().Select( finding => finding.Row );
            Check( selected == ValidationRuleFamily.OriginalAudit ? listed.SequenceEqual( [ audit ] ) : !listed.Any() );
        }
    }

    private static async Task RepeatedRows()
    {
        var registry = new FindingsRegistry();
        var session = await RegistrySession();
        var first = Error();
        var second = Error();
        var warning = Warning();
        var result = Publish( [ first, second, warning ] );
        var rows = new ProblemList( result, null, null, false, null );
        Check( rows.HasNavigableRows && rows.IndexOf( second ) == 1 && rows.IndexOf( first ) == 0 );
        Check( rows.Step( 0, 1 ) == 1 && rows.Step( 0, - 1 ) == 2 && rows.Step( 2, 1 ) == 0 );
        var onlySecond = new ProblemList( result, null, null, false, finding => finding.Id == rows.Items[ 1 ].Id );
        Check( onlySecond.SelectionFrom( rows, 1 ) == 0 && onlySecond.SelectionFrom( rows, 0 ) == - 1 );
        Check( rows.SelectionFrom( onlySecond, 0 ) == 1 && rows.SelectionFrom( onlySecond, 1 ) == - 1 );
        Check( rows.SelectionFrom( rows, - 1 ) == - 1 && onlySecond.Step( - 1, 1 ) == 0 );

        var audit = new ProblemList( result, null, null, true, null );
        Check( !audit.HasNavigableRows && audit.Step( 0, 1 ) is null );
        var renewed = new ProblemList( Publish( [ Error(), Error(), Warning() ] ), null, null, false, null );
        Check( renewed.SelectionFrom( rows, 1 ) == - 1 && renewed.SelectionFrom( rows, 2 ) == 2 );

        // #602 extends c6013f20. A provider can reuse one row object for two occurrences.
        // Only a finding ID within the same run can distinguish them. A different, unique
        // instance with equal evidence still identifies its own occurrence after refresh.
        var shared = new ProblemList( Publish( [ first, first, second ] ), null, null, false, null );
        Check( shared.IndexOf( first ) == - 1 && shared.IndexOf( second ) == 2 );
        Check( shared.SelectionFrom( rows, 0 ) == - 1 && shared.SelectionFrom( rows, 1 ) == 2 );
        Check( shared.SelectionFrom( shared, 1 ) == 1 && shared.Step( 0, 1 ) == 1 );
        return;

        static InspectionRow Error() => new( InspectionRow.IssueCategory, "Check", "duplicate", "source", InspectionRow.ErrorSeverity );

        static InspectionRow Warning() => new( InspectionRow.IssueCategory, "Warning", "unique", "source", InspectionRow.WarningSeverity );

        ProblemFindings Publish( IEnumerable<InspectionRow> issues )
        {
            var run = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
            var snapshot = FindingsSnapshot.ForValidation( run, new( version: session.ChangeVersion, findings: issues ) );
            Check( registry.Publish( snapshot ) );
            return new( snapshot, null );
        }
    }

    private static async Task ListedProblems()
    {
        var registry = new FindingsRegistry();
        var session = await RegistrySession();
        var validation = Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), "matching rule" );
        var ( audit, accessibility ) = ImageAudit( registry, FindingsInput.Of( session ) );
        Check( registry.Publish( validation ) && registry.Publish( accessibility ) );

        var problems = new ProblemFindings( validation, accessibility );
        var first = ( ValidationFinding ) validation.Findings.Single();
        var second = accessibility.Findings.Single();
        Check( problems.Listed( null, null, false, null ).SequenceEqual( [ first, second ] ) );
        Check( ReferenceEquals( problems.Listed( FindingLevel.Error, first.Row.Family, false, null ).Single(), first ) );
        Check( ReferenceEquals( problems.Listed( null, null, true, finding => finding.Message == audit.Evidence ).Single(), second ) );
        Check( !problems.Listed( FindingLevel.Warning, null, false, null ).Any() );

        var next = new ProblemFindings( Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), "matching rule" ), accessibility );
        Check( next.CanKeepSelectionFrom( problems ) );
        var other = await RegistrySession();
        var foreign = new ProblemFindings( Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( other ) ), "matching rule" ), accessibility );
        Check( !foreign.CanKeepSelectionFrom( problems ) && foreign.Accessibility is null );
        Check( foreign.Listed( null, null, false, null ).Single() is ValidationFinding );
        session.SetBook( BookSide.Revision, other.Project.After! );
        var replaced = new ProblemFindings( Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), "matching rule" ), null );
        Check( !replaced.CanKeepSelectionFrom( problems ) );
    }

    private static async Task DraftReviewChanges()
    {
        await using var workspace = ModuleComposition.Build( new ServiceCollection(), [ new FindingsModule() ] );
        var session = await RegistrySession();
        var book = session.Project.After!;
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var committed = buffer.Draft;
        using var scope = new SessionScope<EditingSession>( workspace.GetRequiredService<IServiceScopeFactory>(), session );
        var monitor = scope.Find<DraftReviewMonitor>()!;
        var updates = 0;
        monitor.Published += () => updates ++;
        using var observation = session.ObserveChanges( deliver => deliver(), _ => scope.OnChanged() );
        monitor.Delay = Timeout.InfiniteTimeSpan;
        session.UpdateDraft( buffer, committed.Replace( "universal", "first", StringComparison.Ordinal ) );
        var pending = monitor.Pending;
        Check( !pending.IsCompleted && monitor.Current is null );
        monitor.Delay = TimeSpan.Zero;
        session.UpdateDraft( buffer, committed.Replace( "universal", "second", StringComparison.Ordinal ) );
        await Task.WhenAll( pending, monitor.Pending ).WaitAsync( InspectionTimeout );
        Check( updates == 1 && monitor.Current?.Version == session.ChangeVersion );
        Check( monitor.Current?.Validation.Version == session.ChangeVersion );
        session.UpdateDraft( buffer, "<html" );
        Check( updates == 1 && monitor.Current is null && buffer.Error is not null );
        Check( ReferenceEquals( book, session.Project.After ) && book.GetDocumentSource( buffer.Path ) == committed && !session.CanUndo );
    }

    private static async Task RetiredDraftReview()
    {
        var started = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        using var release = new ManualResetEventSlim();
        var services = new ServiceCollection();
        services.AddSingleton( _ => new ReviewAnalysis( _ =>
        {
            started.TrySetResult();
            return release.Wait( InspectionTimeout ) ? [] : throw new TimeoutException();
        } ) );
        await using var workspace = ModuleComposition.Build( services, [ new FindingsModule() ] );
        var factory = workspace.GetRequiredService<IServiceScopeFactory>();
        var session = await RegistrySession();
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "universal", "updated", StringComparison.Ordinal ) );
        using var first = new SessionScope<EditingSession>( factory, session );
        var old = first.Find<DraftReviewMonitor>()!;
        var stale = 0;
        old.Published += () => stale ++;
        old.Failed += _ => stale ++;
        first.OnChanged();
        try
        {
            await started.Task.WaitAsync( InspectionTimeout );
            first.Dispose();
        }
        finally
        {
            release.Set();
        }
        await old.Pending.WaitAsync( InspectionTimeout );
        Check( stale == 0 && old.Current is null );
        using var next = new SessionScope<EditingSession>( factory, session );
        var adopted = next.Find<DraftReviewMonitor>()!;
        next.OnChanged();
        await adopted.Pending.WaitAsync( InspectionTimeout );
        Check( adopted.Current?.Version == session.ChangeVersion && stale == 0 && old.Current is null );
    }

    private static async Task WorkspaceServices()
    {
        var module = new FindingsModule();
        var session = await RegistrySession();
        var services = new ServiceCollection();
        await using var second = ModuleComposition.Build( services, [ module ] );
        var registry = second.GetRequiredService<FindingsRegistry>();
        var analysis = second.GetRequiredService<ReviewAnalysis>();
        Check( ReferenceEquals( registry, second.GetRequiredService<FindingsRegistry>() ) );
        Check( ReferenceEquals( analysis, second.GetRequiredService<ReviewAnalysis>() ) );
        await using ( var first = ModuleComposition.Build( services, [ module ] ) )
        {
            var other = first.GetRequiredService<FindingsRegistry>();
            var worker = first.GetRequiredService<ReviewAnalysis>();
            Check( !ReferenceEquals( worker, analysis ) && !ReferenceEquals( registry, other ) );
            Check( await other.PrepareValidationAsync( worker, session, false ) );
            Check( registry.Current( session, FindingSource.Validation ) is null );
        }
        Check( await registry.PrepareValidationAsync( analysis, session, false ) );
        Check( registry.Current( session, FindingSource.Validation ) is not null && services.Count == 0 );

        var supplied = new ReviewAnalysis( _ => [] );
        services.AddSingleton( _ => supplied );
        await using var custom = ModuleComposition.Build( services, [ module ] );
        Check( ReferenceEquals( supplied, custom.GetServices<ReviewAnalysis>().Single() ) );
        HashSet<ModuleId> omitted = [ module.Descriptor.Id ];
        await using var disabled = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: omitted );
        Check( disabled.GetService<FindingsRegistry>() is null && disabled.GetService<ReviewAnalysis>() is null );
    }

    private static async Task StaleResolution()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var input = FindingsInput.Of( session );
        var old = Validated( registry.Begin( FindingSource.Validation, input ), "obsolete report" );
        Check( registry.Publish( old ) );
        var current = Validated( registry.Begin( FindingSource.Validation, input ), "updated report" );
        Check( registry.Publish( current ) );

        var changes = 0;
        registry.Changed += ( _, _ ) => changes ++;
        var stale = current.Resolve( [ old.Findings[ 0 ].Id ], FindingResolution.Ignored );
        Check( !registry.Revise( current, stale ), "An obsolete finding was reported as resolved" );
        Check( changes == 0 && ReferenceEquals( current, registry.Current( session, FindingSource.Validation ) ) );

        var ignored = current.Resolve( [ current.Findings[ 0 ].Id ], FindingResolution.Ignored );
        Check( registry.Revise( current, ignored ) && changes == 1 );
        Check( !registry.Revise( ignored, ignored ) && changes == 1 );
    }

    private static async Task<EditingSession> RegistrySession()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await Sample( "revision.epub" ) );
        return session;
    }

    private static FindingsSnapshot Validated( FindingsRun run, string value ) => FindingsSnapshot.ForValidation( run,
        new( version: run.Input.DraftVersion, findings: [ new InspectionRow( InspectionRow.IssueCategory, "Rule", value, "book", InspectionRow.ErrorSeverity ) ] ) );
}
