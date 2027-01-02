using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

public sealed partial class FindingsSuite : BookFixtureSuite
{
    // Issue #602 (typed finding identity, source and scope, category/severity, stable anchor, input revision/draft version):
    // validation, proofing and the accessibility audit keep their own evidence, but every finding answers the same questions,
    // and no two runs share an identity, so an outdated finding can never pass for a current one.
    [ Fact( DisplayName = "Findings registry results give every finding a typed identity source scope category severity anchor and input version" ) ]
    public async Task PreservesTypedEvidence()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var input = FindingsInput.Of( session );
        Assert.True( ReferenceEquals( input.Revision, session.Project.After )
            && input.DraftVersion == session.ChangeVersion
            && ReferenceEquals( input.Context, session ) );
        var located = new InspectionRow( InspectionRow.IssueCategory, "Duplicate ID", "twice", "book.xhtml", InspectionRow.ErrorSeverity )
        {
            Source = new( BookSide.Revision, "book.xhtml", "<p id='twice'/>", 3, 9, 1, 4 )
        };
        var bookWide = new InspectionRow( InspectionRow.IssueCategory, "Package", "no nav", "book", InspectionRow.WarningSeverity );
        var validationRun = registry.Begin( FindingSource.Validation, input );
        var validation = FindingsSnapshot.ForValidation( validationRun, new( version: input.DraftVersion, findings: [ located, bookWide ] ) );
        Assert.True( registry.Publish( validation ) && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Completed );
        var exact = ( ValidationFinding ) validation.Findings[ 0 ];
        Assert.True( exact is { Severity: FindingLevel.Error, Scope: FindingScope.Range, Source: FindingSource.Validation, Message: "twice" }
            && exact.Anchor == new FindingAnchor( BookSide.Revision, "book.xhtml", 3, 9 )
            && ReferenceEquals( exact.Row, located )
            && exact.Category.Equals( located.Family ),
            "A validation finding did not keep its anchor, severity and rule family" );
        Assert.True( validation.Findings[ 1 ] is { Scope: FindingScope.Book, Severity: FindingLevel.Warning }
            && validation.Counts == new FindingCounts( 1, 1, 0 ) );
        var proofingRun = registry.Begin( FindingSource.Proofing, input );
        var typo = new ProofingDiagnostic( "book.xhtml", new( 5, 2 ), "ﬀ", Suggestion: new( 5, 2, "ﬀ", "ff", "ligature" ) );
        var proofing = FindingsSnapshot.ForProofing( proofingRun, [ typo ], [ ( typo with
        {
            Range = new( 9, 2 )
        }, FindingResolution.Ignored ) ] );
        Assert.True( proofing.Findings is [ ProofingFinding { Correctable: true, Resolution: FindingResolution.Open, Severity: FindingLevel.Suggestion }, ProofingFinding { Resolution: FindingResolution.Ignored } ]
            && proofing.Findings[ 0 ].Category.Equals( ProofingDiagnosticKind.Typography )
            && proofing.Open.Length == 1,
            "A proofing result did not keep its open and resolved findings" );
        var ( audit, accessibility ) = ImageAudit( registry, input );
        Assert.True( accessibility.Findings is [ AccessibilityAuditFinding { Severity: FindingLevel.Error, Correctable: false, Scope: FindingScope.Range } found ]
            && ReferenceEquals( found.Audit, audit ) );
        FindingId[] ids = [ .. validation.Findings.Concat( proofing.Findings ).Concat( accessibility.Findings ).Select( finding => finding.Id ) ];
        Assert.True( ids.Distinct().Count() == ids.Length && validationRun.Number != proofingRun.Number, "Two findings share an identity" );
    }

    // Issue #602 (stale asynchronous work cannot overwrite current findings; cancelled runs): only the latest run of a
    // source publishes. A late older run, a cancelled run and a run over an older draft of the same revision all leave the
    // published result in place, and the run state says what happened to each.
    [ Fact( DisplayName = "Findings registry refuses late older cancelled and outdated runs and keeps the current findings" ) ]
    public async Task RejectsLateRuns()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var changes = 0;
        registry.Changed += ( _, _ ) => changes ++;
        var older = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var newer = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        Assert.Equal( FindingsRunState.Running, registry.RunState( session, FindingSource.Validation ) );
        var current = Validated( newer, "newer" );
        Assert.True( registry.Publish( current ) && changes == 1 );
        Assert.True( !registry.Publish( Validated( older, "late older" ) )
            && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current ), "A late older run overwrote the newer findings" );
        var cancelled = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        registry.Cancel( cancelled );
        Assert.True( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Cancelled
            && !registry.Publish( Validated( cancelled, "cancelled" ) )
            && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current )
            && changes == 1,
            "A cancelled run published its findings" );
        // A newer run that was cancelled does not let the older one it superseded publish either.
        var first = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        registry.Cancel( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ) );
        Assert.True( !registry.Publish( Validated( first, "superseded" ) ) && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current ) );
        var outdated = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) with
        {
            DraftVersion = current.Input.DraftVersion - 1
        } );
        Assert.True( !registry.Publish( Validated( outdated, "outdated" ) )
            && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Superseded, "A run over an older draft version replaced the findings of a newer one" );
        // Some providers fail before finishing a snapshot, so only their run state should change.
        var interrupted = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        registry.Fail( interrupted );
        registry.Cancel( interrupted );
        Assert.True( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Failed
            && !registry.Publish( Validated( interrupted, "late completion after failure" ) )
            && ReferenceEquals( registry.Current( session, FindingSource.Validation ), current )
            && changes == 1,
            "A run that failed before publishing changed the last result or was later marked cancelled" );
        var failed = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        // Issue #602 (failed result capability): partial rows can be kept as evidence but are not current or actionable.
        var failure = Validated( failed, "partial finding" ) with
        {
            Failure = "Inspector failed"
        };
        Assert.True( registry.Publish( failure )
            && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Failed
            && failure.Counts == default
            && registry.Counts( session ) == default, "A failed run was counted as a result" );
        var partial = failure.Findings.Single();
        Assert.True( ReferenceEquals( registry.Current( session, FindingSource.Validation ), failure )
            && failure.Open.IsEmpty
            && !registry.IsCurrent( session, failure )
            && !registry.IsCurrent( session, partial )
            && registry.Refusal( session, partial, new( BookSide.Revision, false ), FindingAction.Ignore ) == FindingRefusal.Stale
            && !registry.Revise( failure, failure.Resolve( [ partial.Id ], FindingResolution.Ignored ) ),
            "A failed run exposed an actionable finding or lost its failure evidence" );
    }

    // Issue #602 (stale completion): edits to the inputs invalidate a run before another run starts. Validation
    // depends on both committed books and the profile, while uncommitted draft edits do not invalidate it.
    [ Fact( DisplayName = "Findings registry refuses a scan of an older draft book or validation profile without a newer run" ) ]
    public async Task RejectsOlderInputs()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var input = FindingsInput.Of( session );
        var publishedProofing = FindingsSnapshot.ForProofing( registry.Begin( FindingSource.Proofing, input ),
            [ new( "book.xhtml", new( 0, 1 ), "x", Suggestion: new( 0, 1, "x", "y", "spelling" ) ) ],
            [] );
        Assert.True( registry.Publish( publishedProofing ) );
        var proofing = registry.Begin( FindingSource.Proofing, input );
        var audit = registry.Begin( FindingSource.Accessibility, input );
        var validation = registry.Begin( FindingSource.Validation, input );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, "<html" );
        var committed = Validated( validation, "committed" );
        Assert.False( registry.Publish( FindingsSnapshot.ForProofing( proofing, [], [] ) ) );
        Assert.False( registry.Publish( FindingsSnapshot.ForAccessibility( audit, [] ) ) );
        Assert.Equal( FindingsRunState.Superseded, registry.RunState( session, FindingSource.Proofing ) );
        Assert.Equal( FindingsRunState.Superseded, registry.RunState( session, FindingSource.Accessibility ) );
        Assert.True( registry.Publish( committed ), "Editing a draft prevented validation of the committed book" );
        // Issue #602: a changed draft makes existing proofing ranges stale while validation still describes the committed book.
        var finding = publishedProofing.Findings.Single();
        Assert.True( !registry.IsCurrent( session, finding )
            && registry.Refusal( session, finding, new( BookSide.Revision, false ), FindingAction.Correct ) == FindingRefusal.Stale
            && !registry.Revise( publishedProofing, publishedProofing.Resolve( [ finding.Id ], FindingResolution.Ignored ) ),
            "The registry still allowed changes to a finding from before the new draft" );
        Assert.True( registry.IsCurrent( session, committed ), "Editing a draft made committed validation unusable" );
        // Issue #470: comparison presentation does not change either book or the validation profile.
        var duringComparison = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var comparison = session.Project.Options;
        session.ChangeComparisonOptions( comparison with
        {
            IgnoreWhitespace = !comparison.IgnoreWhitespace
        } );
        var comparisonResult = Validated( duringComparison, "same committed inputs" );
        Assert.True( registry.IsCurrent( session, committed )
            && registry.Publish( comparisonResult ), "Changing comparison settings invalidated committed validation" );
        buffer.Discard();
        var pending = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        Assert.False( registry.Publish( Validated( pending, "previous book" ) ) );
        Assert.True( ReferenceEquals( registry.Current( session, FindingSource.Validation ), comparisonResult ) );
        var beforeOriginal = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        session.SetBook( BookSide.Original, await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ) );
        Assert.False( registry.Publish( Validated( beforeOriginal, "without original" ) ), "Validation published after its original changed" );
        var beforeProfile = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        session.ChangeValidationProfile( session.Project.Profile with
        {
            AllowInlineStyles = !session.Project.Profile.AllowInlineStyles
        } );
        Assert.False( registry.Publish( Validated( beforeProfile, "previous profile" ) ), "Validation published after its profile changed" );
        var beforeResource = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        session.Project.After!.Resources[ "new.txt" ] = [ ( byte ) 'a' ];
        Assert.False( registry.Publish( Validated( beforeResource, "previous resources" ) ), "Validation published after an in-place resource change" );
        Assert.True( registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Superseded
            && ReferenceEquals( registry.Current( session, FindingSource.Validation ), comparisonResult ), "An outdated result replaced the last published validation" );
        var current = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        Assert.True( registry.Publish( Validated( current, "current book" ) ) );
    }

    // Issue #602 (independent contexts and cancellation; shared counts and navigation): each session keeps its own results,
    // cancelling in one leaves the other, and the counts and previous/next that every consumer reads come from one place.
    [ Fact( DisplayName = "Findings registry keeps independent contexts and gives every consumer the same counts and navigation" ) ]
    public async Task SeparatesContexts()
    {
        var first = await RegistrySession();
        var second = await RegistrySession();
        var registry = new FindingsRegistry();
        var published = Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( first ) ), "first" );
        Assert.True( registry.Publish( published ) );
        var other = registry.Begin( FindingSource.Validation, FindingsInput.Of( second ) );
        registry.Cancel( other );
        Assert.True( ReferenceEquals( registry.Current( first, FindingSource.Validation ), published )
            && registry.Current( second, FindingSource.Validation ) is null
            && registry.RunState( first, FindingSource.Validation ) == FindingsRunState.Completed,
            "Cancelling one session's run touched another session" );
        var proofingRun = registry.Begin( FindingSource.Proofing, FindingsInput.Of( first ) );
        ProofingDiagnostic[] typos = [ new( "a.xhtml", new( 1, 1 ), "a" ),
            new( "a.xhtml", new( 4, 1 ), "b" ),
            new( "a.xhtml", new( 8, 1 ), "c" ) ];
        var proofing = FindingsSnapshot.ForProofing( proofingRun, typos, [] );
        Assert.True( registry.Publish( proofing )
            && registry.Counts( first ) == new FindingCounts( 1, 0, 3 )
            && registry.Counts( first, FindingSource.Proofing ) == new FindingCounts( 0, 0, 3 )
            && registry.Counts( second ) == default,
            "The registry did not count the open findings of each source and context" );
        var resolved = proofing.Resolve( [ proofing.Findings[ 1 ].Id ], FindingResolution.Ignored );
        Assert.True( registry.Revise( proofing, resolved ) && registry.Counts( first, FindingSource.Proofing ) == new FindingCounts( 0, 0, 2 ) );
        // Issue #602 (shared counts): open totals agree while resolved findings stay in the snapshot for review.
        Assert.True( resolved.Counts == registry.Counts( first, FindingSource.Proofing ) && resolved.Findings.Length == 3 );
        Assert.False( registry.Revise( proofing, proofing.Resolve( [ proofing.Findings[ 0 ].Id ], FindingResolution.Accepted ) ), "A decision about a replaced snapshot was recorded" );
        // Previous and next skip the resolved finding, wrap at either end and start at an end without a selection.
        Assert.True( FindingNavigation.Step( 3, - 1, 1, Open ) == 0
            && FindingNavigation.Step( 3, - 1, - 1, Open ) == 2
            && FindingNavigation.Step( 3, 0, 1, Open ) == 2
            && FindingNavigation.Step( 3, 2, 1, Open ) == 0
            && FindingNavigation.Step( 3, 0, - 1, Open ) == 2
            && FindingNavigation.Step( 0, - 1, 1, Open ) is null
            && FindingNavigation.Step( 3, 0, 1, _ => false ) is null,
            "Finding navigation did not skip resolved findings or wrap" );
        var accepted = resolved.Resolve( [ resolved.Findings[ 0 ].Id ], FindingResolution.Accepted );
        Assert.True( registry.Revise( resolved, accepted )
            && accepted.Counts == new FindingCounts( 0, 0, 1 )
            && registry.Counts( first ) == new FindingCounts( 1, 0, 1 )
            && accepted.Findings.Length == 3 );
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
        Assert.True( !registry.Revise( accepted, replaced )
            && !registry.Revise( accepted, reordered )
            && !registry.Revise( accepted, resolved )
            && ReferenceEquals( registry.Current( first, FindingSource.Proofing ), accepted )
            && registry.IsCurrent( first, accepted.Findings[ 2 ] ),
            "A resolution changed a finding's anchor or order, reopened a resolved row, or disturbed the published result" );
        var uninitialized = accepted with
        {
            Findings = default
        };
        var missingRow = accepted with
        {
            Findings = accepted.Findings.SetItem( 2, null! )
        };
        Assert.True( !registry.Revise( accepted, uninitialized )
            && !registry.Revise( accepted, missingRow )
            && ReferenceEquals( registry.Current( first, FindingSource.Proofing ), accepted ), "A resolution without all of the published rows was accepted or replaced the snapshot" );
        registry.Withdraw( first, FindingSource.Proofing );
        Assert.True( registry.Current( first, FindingSource.Proofing ) is null && registry.Counts( first ) == new FindingCounts( 1, 0, 0 ) );
        return;
        bool Open( int index ) => resolved.Findings[ index ].Resolution == FindingResolution.Open;
    }

    // Issue #602 (typed identity and context ownership): a finding ID and its evidence belong to one source and run.
    [ Fact( DisplayName = "Foreign, duplicated or wrongly typed findings cannot replace a registry result" ) ]
    public async Task RejectsForeignFindings()
    {
        var session = await RegistrySession();
        var input = FindingsInput.Of( session );
        var active = new FindingsRegistry();
        var other = new FindingsRegistry();
        var issue = new ProofingDiagnostic( "book.xhtml", new( 0, 1 ), "x", Suggestion: new( 0, 1, "x", "y", "spelling" ) );
        var current = FindingsSnapshot.ForProofing( active.Begin( FindingSource.Proofing, input ), [ issue ], [] );
        var foreign = FindingsSnapshot.ForProofing( other.Begin( FindingSource.Proofing, input ), [ issue ], [] );
        Assert.True( active.Publish( current ) && other.Publish( foreign ) );
        Assert.True( current.Findings[ 0 ].Id != foreign.Findings[ 0 ].Id
            && !active.IsCurrent( session, foreign.Findings[ 0 ] )
            && active.Refusal( session, foreign.Findings[ 0 ], new( BookSide.Revision, false ), FindingAction.Correct ) == FindingRefusal.Stale,
            "A foreign finding was mistaken for a current finding and could be corrected" );
        var nextRun = active.Begin( FindingSource.Proofing, input );
        var next = FindingsSnapshot.ForProofing( nextRun, [ issue, new( "book.xhtml", new( 2, 1 ), "z" ) ], [] );
        var validationRow = new InspectionRow( InspectionRow.IssueCategory, "Rule", "wrong source", "book", InspectionRow.ErrorSeverity );
        var changes = 0;
        active.Changed += ( _, _ ) => changes ++;
        Assert.True( !active.Publish( next with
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
        Assert.True( active.Publish( next )
            && changes == 1
            && active.IsCurrent( session, next.Findings[ 1 ] ), "The same run could not publish its valid result" );
    }

    // Issue #602 (corrections target the editable canonical session only; read-only behavior): the read-only original,
    // the PDF, a resolved finding, a finding of an outdated result and a finding that only reports a problem each refuse a
    // correction with their own reason; an ignore needs no suggestion. Issue #602 (invalid drafts are kept): registering
    // results reads the session and never touches its valid or invalid drafts.
    [ Fact( DisplayName = "Findings registry refuses corrections from the read-only original outdated results and resolved findings and keeps invalid drafts" ) ]
    public async Task ProtectsReadOnlySources()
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
        Assert.True( registry.Publish( outdated ) );
        var run = registry.Begin( FindingSource.Proofing, FindingsInput.Of( session ) );
        var results = FindingsSnapshot.ForProofing( run, [ typo, plain ], [] );
        Assert.True( registry.Publish( results ) && run.Input.DraftVersion == session.ChangeVersion );
        FindingTarget revision = new( BookSide.Revision, false ), original = new( BookSide.Original, false ), pdf = new( BookSide.Revision, true );
        var correctable = results.Findings[ 0 ];
        Assert.True( registry.Refusal( session, correctable, revision, FindingAction.Correct ) is null
            && registry.Refusal( session, correctable, original, FindingAction.Correct ) == FindingRefusal.ReadOnly
            && registry.Refusal( session, correctable, original, FindingAction.Ignore ) == FindingRefusal.ReadOnly
            && registry.Refusal( session, correctable, pdf, FindingAction.Correct ) == FindingRefusal.ReadOnly,
            "A correction was offered from the read-only original or the PDF" );
        Assert.True( registry.Refusal( session, outdated.Findings[ 0 ], revision, FindingAction.Correct ) == FindingRefusal.Stale
            && registry.Refusal( session, results.Findings[ 1 ], revision, FindingAction.Correct ) == FindingRefusal.NotCorrectable
            && registry.Refusal( session, results.Findings[ 1 ], revision, FindingAction.Ignore ) is null );
        // Issue #602: matching a live row ID never authorizes evidence for a different source range.
        var moved = new ProofingFinding( correctable.Id, plain );
        Assert.True( registry.IsCurrent( session, correctable )
            && !registry.IsCurrent( session, moved )
            && registry.Refusal( session, moved, revision, FindingAction.Correct ) == FindingRefusal.Stale, "A different range could use the identity of a current finding" );
        // Saving a project ignore rule marks the session changed without changing its revision.
        session.Touch();
        var ignored = results.Resolve( [ correctable.Id ], FindingResolution.Ignored );
        Assert.True( registry.Revise( results, ignored )
            && registry.Refusal( session, ignored.Findings[ 0 ], revision, FindingAction.Ignore ) == FindingRefusal.Resolved );
        // Issue #602: a caller holding a row from before an ignore must still see the published resolution.
        Assert.True( registry.Refusal( session, correctable, revision, FindingAction.Correct ) == FindingRefusal.Resolved
            && registry.Refusal( session, correctable, revision, FindingAction.Ignore ) == FindingRefusal.Resolved
            && registry.Refusal( session, results.Findings[ 1 ], revision, FindingAction.Ignore ) is null,
            "The registry offered an action on a resolved finding or blocked a different open finding" );
        var audited = new InspectionRow( InspectionRow.ChangeCategory, "Page marker removed", "7", "original.xhtml", InspectionRow.WarningSeverity )
        {
            Source = new( BookSide.Original, "original.xhtml", "<span/>", 0, 7 )
        };
        var validation = FindingsSnapshot.ForValidation( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), new( findings: [ audited ] ) );
        Assert.True( registry.Publish( validation )
            && registry.Refusal( session, validation.Findings[ 0 ], revision, FindingAction.Ignore ) == FindingRefusal.ReadOnly, "A finding anchored in the read-only original was offered for change" );
        Assert.True( buffer is { Draft: "<html", Error: not null, Modified: true }
            && session.Project.After!.GetDocumentSource( "book.xhtml" ) == source, "Registering findings changed the invalid draft or the committed revision" );
        // Issue #602: published rows cannot be acted on after an in-place revision change, even before the next scan.
        session.Project.After!.Resources[ "replacement.txt" ] = [ ( byte ) 'a' ];
        var open = ignored.Findings[ 1 ];
        Assert.True( !registry.IsCurrent( session, open )
            && registry.Refusal( session, open, revision, FindingAction.Ignore ) == FindingRefusal.Stale
            && !registry.Revise( ignored, ignored.Resolve( [ open.Id ], FindingResolution.Ignored ) )
            && ReferenceEquals( registry.Current( session, FindingSource.Proofing ), ignored ),
            "The registry allowed a finding from the previous revision to be changed" );
    }

    // #602 and #470: filters on a shared result belong to the project, base workspace and optional custom workspace.
    [ Fact( DisplayName = "Problem filters stay independent across projects and custom workspaces" ) ]
    public void WorkspaceFilters()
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
        Assert.True( history.SwitchTo( state, null, empty ) is null );
        Assert.True( history.SwitchTo( state, null, review ) is null );
        Assert.True( history.SwitchTo( state, "first", review ) == empty );
        Assert.True( history.SwitchTo( state, "second", audit ) == empty );
        Assert.True( history.SwitchTo( state, "first", notes ) == audit );
        Assert.True( history.SwitchTo( other, "first", audit ) == empty );
        Assert.True( history.SwitchTo( state, "second", review ) == notes );
        state.Workspace = WorkspaceKind.Structure;
        Assert.True( history.SwitchTo( state, null, notes ) == empty );
        state.Workspace = WorkspaceKind.Review;
        Assert.True( history.SwitchTo( state, null, audit ) == review );
        Assert.True( history.SwitchTo( other, "first", review ) == review );
    }

    // #602 and #464: search applies to localized rows after scope and severity, without changing the saved query.
    [ Fact( DisplayName = "Problem search trims only the query and preserves the published audit identity" ) ]
    public async Task FilteredSearch()
    {
        var registry = new FindingsRegistry();
        var input = FindingsInput.Of( await RegistrySession() );
        var validation = Validated( registry.Begin( FindingSource.Validation, input ), "rule" );
        var ( _, accessibility ) = ImageAudit( registry, input );
        Assert.True( registry.Publish( validation ) && registry.Publish( accessibility ) );
        var results = new ProblemFindings( validation, accessibility );
        var filters = new ProblemFilters( FindingLevel.Error, null, true, "  слика  " );
        var audit = accessibility.Findings.Single();
        var calls = 0;
        var rows = filters.Apply( results, Matches );
        Assert.True( calls == 1 && ReferenceEquals( rows.Items.Single(), audit ) && filters.Search == "  слика  " );
        Assert.True( ( filters with
        {
            Severity = FindingLevel.Warning
        } ).Apply( results, Matches ).Items.IsEmpty );
        Assert.True( ( filters with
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
    // #602: pause the real inspector until a newer run has published, then deliver the old answer last.
    [ Fact( DisplayName = "An analysis that loses publication cannot complete the refresh" ) ]
    public async Task SupersededValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        using var release = new ManualResetEventSlim();
        using var analysis = new ReviewAnalysis( _ => release.Wait( InspectionTimeout ) ? [] : throw new TimeoutException() );
        var pending = registry.PrepareValidationAsync( analysis, session, true, ct: TestContext.Current.CancellationToken );
        var run = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var winner = Validated( run, "updated report" );
        var published = registry.Publish( winner );
        release.Set();
        var completed = await pending;
        Assert.True( published && analysis.ValidationRuns == 1 );
        Assert.False( completed, "A superseded analysis reported success after the registry refused its result" );
        Assert.True( ReferenceEquals( winner, registry.Current( session, FindingSource.Validation ) ) );
        Assert.True( await registry.PrepareValidationAsync( analysis, session, false, ct: TestContext.Current.CancellationToken ) );
        Assert.True( analysis.ValidationRuns == 2 && registry.Current( session, FindingSource.Validation ) is { Findings.IsEmpty: true } );
    }

    // #470 and #602 (6f38d342). A listener can publish a newer validation while the original
    // result is being announced. The older empty check cannot refresh the ribbon or table.
    [ Fact( DisplayName = "A validation replaced during publication cannot refresh the workspace" ) ]
    public async Task ReplacedValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        using var analysis = new ReviewAnalysis( _ => [] );
        registry.Changed += Replace;
        Assert.False( await registry.PrepareValidationAsync( analysis, session, true, ct: TestContext.Current.CancellationToken ) );
        Assert.True( analysis.Validation.Issues.IsEmpty && registry.Counts( session, FindingSource.Validation ).Errors == 1 );
        Assert.True( await registry.PrepareValidationAsync( analysis, session, false, ct: TestContext.Current.CancellationToken ) );
        Assert.True( analysis.ValidationRuns == 2 && registry.Counts( session ) == default );
        return;
        void Replace( EditingSession context, FindingSource source )
        {
            registry.Changed -= Replace;
            var run = registry.Begin( source, FindingsInput.Of( context ) );
            Assert.True( registry.Publish( Validated( run, "replacement" ) ) );
        }
    }

    // #470 and #602 (6f38d342). A failure is visible to the host but never counts as a clean
    // result or serves as the next refresh's cached success.
    [ Fact( DisplayName = "A current validation failure is shown and a later refresh retries the inspector" ) ]
    public async Task FailedValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var attempts = 0;
        using var analysis = new ReviewAnalysis( _ => ++ attempts == 1 ? throw new InvalidOperationException( "inspection failed" ) : [] );
        Assert.True( await registry.PrepareValidationAsync( analysis, session, true, ct: TestContext.Current.CancellationToken ) );
        Assert.True( registry.Current( session, FindingSource.Validation ) is { Failure: "inspection failed" } );
        Assert.Equal( FindingsRunState.Failed, registry.RunState( session, FindingSource.Validation ) );
        Assert.True( await registry.PrepareValidationAsync( analysis, session, false, ct: TestContext.Current.CancellationToken ) );
        Assert.True( attempts == 2 && registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Completed );
    }

    // #602: an ordinary refresh keeps the selection, a forced check replaces it and a cancelled check preserves it.
    [ Fact( DisplayName = "Validation refresh keeps the same rows only for the same completed check" ) ]
    public async Task RefreshValidation()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        using var analysis = new ReviewAnalysis( _ => [ new( InspectionRow.IssueCategory, "Rule", "detail", "book", InspectionRow.ErrorSeverity ) ] );
        var changes = 0;
        registry.Changed += ( _, _ ) => changes ++;
        Assert.True( await registry.PrepareValidationAsync( analysis, session, false, ct: TestContext.Current.CancellationToken ) );
        var initial = registry.Current( session, FindingSource.Validation );
        Assert.True( initial is { Findings.Length: 1 } );
        Assert.True( await registry.PrepareValidationAsync( analysis, session, false, ct: TestContext.Current.CancellationToken ) );
        Assert.True( changes == 1 && analysis.ValidationRuns == 1 && ReferenceEquals( initial, registry.Current( session, FindingSource.Validation ) ) );
        Assert.True( await registry.PrepareValidationAsync( analysis, session, true, ct: TestContext.Current.CancellationToken ) );
        var updated = registry.Current( session, FindingSource.Validation );
        Assert.True( changes == 2 && analysis.ValidationRuns == 2 && !ReferenceEquals( initial, updated ) );
        Assert.True( !registry.IsCurrent( session, initial.Findings[ 0 ] ) && registry.IsCurrent( session, updated!.Findings[ 0 ] ) );
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var cancelled = registry.PrepareValidationAsync( analysis, session, true, cancellation.Token );
        try
        {
            await cancelled;
        }
        catch ( OperationCanceledException ) when ( cancelled.IsCanceled )
        {
            Assert.Equal( FindingsRunState.Cancelled, registry.RunState( session, FindingSource.Validation ) );
        }

        Assert.True( cancelled.IsCanceled && changes == 2 && ReferenceEquals( updated, registry.Current( session, FindingSource.Validation ) ) );
    }

    private static ( AccessibilityFinding Audit, FindingsSnapshot Snapshot ) ImageAudit( FindingsRegistry registry, FindingsInput input )
    {
        var audit = new AccessibilityFinding( AccessibilityRule.ImageWithoutAlternative, AccessibilitySeverity.Error, "book.xhtml", 12, 20, "<img src='a.png'>" );
        return ( audit, FindingsSnapshot.ForAccessibility( registry.Begin( FindingSource.Accessibility, input ), [ audit ] ) );
    }

    // #646 and #470: preserve every stable ID and its target family, including the distinct reset command.
    [ Fact( DisplayName = "Validation commands map exactly to the selectable problem families in order" ) ]
    public async Task CategoryCommands()
    {
        string[] expected = [ "problem-category-all", "problem-category-links-ids", "problem-category-css", "problem-category-notes", "problem-category-pages", "problem-category-package", "problem-category-markup", "problem-category-original-audit" ];
        Assert.True( ValidationCategoryCommands.Ids.SequenceEqual( expected ) );
        var families = Enum.GetValues<ValidationRuleFamily>().Where( family => family != ValidationRuleFamily.Other ).ToArray();
        Assert.True( ValidationCategoryCommands.Families.SequenceEqual( families ) && expected.Length == families.Length + 1 );
        Assert.True( ValidationCategoryCommands.TryFind( expected[ 0 ], out var all ) && all is null );
        Assert.False( ValidationCategoryCommands.TryFind( "problem-category-css-extra", out _ ) );
        Assert.False( ValidationCategoryCommands.TryFind( "problem-category-", out _ ) );
        var session = await RegistrySession();
        var run = new FindingsRegistry().Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        var audit = new InspectionRow( InspectionRow.ChangeCategory, "Audit", "changed", "book.xhtml" );
        var other = new InspectionRow( InspectionRow.IssueCategory, "External", "external", "book.xhtml" );
        var validation = FindingsSnapshot.ForValidation( run, new( version: run.Input.DraftVersion, findings: [ audit, other ] ) );
        var problems = new ProblemFindings( validation, null );
        Assert.Equal( 2, problems.Listed( null, all, false, null ).Count() );
        for ( var index = 0; index < families.Length; index ++ )
        {
            Assert.True( ValidationCategoryCommands.TryFind( expected[ index + 1 ], out var selected ) && selected == families[ index ] );
            var listed = problems.Listed( null, selected, false, null ).OfType<ValidationFinding>().Select( finding => finding.Row );
            Assert.True( selected == ValidationRuleFamily.OriginalAudit ? listed.SequenceEqual( [ audit ] ) : !listed.Any() );
        }
    }

    // #602: filtering preserves the exact occurrence, including when another item has identical validation evidence.
    [ Fact( DisplayName = "Problem selection and stepping distinguish equal evidence and new checks" ) ]
    public async Task RepeatedRows()
    {
        var registry = new FindingsRegistry();
        var session = await RegistrySession();
        var first = Error();
        var second = Error();
        var warning = Warning();
        var result = Publish( [ first, second, warning ] );
        var rows = new ProblemList( result, null, null, false, null );
        Assert.True( rows.HasNavigableRows && rows.IndexOf( second ) == 1 && rows.IndexOf( first ) == 0 );
        Assert.True( rows.Step( 0, 1 ) == 1 && rows.Step( 0, - 1 ) == 2 && rows.Step( 2, 1 ) == 0 );
        var onlySecond = new ProblemList( result, null, null, false, finding => finding.Id == rows.Items[ 1 ].Id );
        Assert.True( onlySecond.SelectionFrom( rows, 1 ) == 0 && onlySecond.SelectionFrom( rows, 0 ) == - 1 );
        Assert.True( rows.SelectionFrom( onlySecond, 0 ) == 1 && rows.SelectionFrom( onlySecond, 1 ) == - 1 );
        Assert.True( rows.SelectionFrom( rows, - 1 ) == - 1 && onlySecond.Step( - 1, 1 ) == 0 );
        var audit = new ProblemList( result, null, null, true, null );
        Assert.True( !audit.HasNavigableRows && audit.Step( 0, 1 ) is null );
        var renewed = new ProblemList( Publish( [ Error(), Error(), Warning() ] ), null, null, false, null );
        Assert.True( renewed.SelectionFrom( rows, 1 ) == - 1 && renewed.SelectionFrom( rows, 2 ) == 2 );
        // #602 extends c6013f20. A provider can reuse one row object for two occurrences.
        // Only a finding ID within the same run can distinguish them. A different, unique
        // instance with equal evidence still identifies its own occurrence after refresh.
        var shared = new ProblemList( Publish( [ first, first, second ] ), null, null, false, null );
        Assert.True( shared.IndexOf( first ) == - 1 && shared.IndexOf( second ) == 2 );
        Assert.True( shared.SelectionFrom( rows, 0 ) == - 1 && shared.SelectionFrom( rows, 1 ) == 2 );
        Assert.True( shared.SelectionFrom( shared, 1 ) == 1 && shared.Step( 0, 1 ) == 1 );
        return;
        static InspectionRow Error() => new( InspectionRow.IssueCategory, "Check", "duplicate", "source", InspectionRow.ErrorSeverity );
        static InspectionRow Warning() => new( InspectionRow.IssueCategory, "Warning", "unique", "source", InspectionRow.WarningSeverity );
        ProblemFindings Publish( IEnumerable<InspectionRow> issues )
        {
            var run = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
            var snapshot = FindingsSnapshot.ForValidation( run, new( version: session.ChangeVersion, findings: issues ) );
            Assert.True( registry.Publish( snapshot ) );
            return new( snapshot, null );
        }
    }

    // #602: the Problems table filters both providers but never borrows rows or selection from another session.
    [ Fact( DisplayName = "Listed problems keep provider order filters and selection inside one context" ) ]
    public async Task ListedProblems()
    {
        var registry = new FindingsRegistry();
        var session = await RegistrySession();
        var validation = Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), "matching rule" );
        var ( audit, accessibility ) = ImageAudit( registry, FindingsInput.Of( session ) );
        Assert.True( registry.Publish( validation ) && registry.Publish( accessibility ) );
        var problems = new ProblemFindings( validation, accessibility );
        var first = ( ValidationFinding ) validation.Findings.Single();
        var second = accessibility.Findings.Single();
        Assert.True( problems.Listed( null, null, false, null ).SequenceEqual( [ first, second ] ) );
        Assert.True( ReferenceEquals( problems.Listed( FindingLevel.Error, first.Row.Family, false, null ).Single(), first ) );
        Assert.True( ReferenceEquals( problems.Listed( null, null, true, finding => finding.Message == audit.Evidence ).Single(), second ) );
        Assert.False( problems.Listed( FindingLevel.Warning, null, false, null ).Any() );
        var next = new ProblemFindings( Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), "matching rule" ), accessibility );
        Assert.True( next.CanKeepSelectionFrom( problems ) );
        var other = await RegistrySession();
        var foreign = new ProblemFindings( Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( other ) ), "matching rule" ), accessibility );
        Assert.True( !foreign.CanKeepSelectionFrom( problems ) && foreign.Accessibility is null );
        Assert.True( foreign.Listed( null, null, false, null ).Single() is ValidationFinding );
        session.SetBook( BookSide.Revision, other.Project.After! );
        var replaced = new ProblemFindings( Validated( registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) ), "matching rule" ), null );
        Assert.False( replaced.CanKeepSelectionFrom( problems ) );
    }

    /// <summary>The workspace's monitor of a session's drafts, told of every change as the window tells it, with the number of results it published.</summary>
    private sealed class MonitoredDrafts : IDisposable
    {
        private readonly SessionScope<EditingSession> _scope;
        private readonly IDisposable _observation;

        internal MonitoredDrafts( IServiceProvider workspace, EditingSession session )
        {
            _scope = new( workspace.GetRequiredService<IServiceScopeFactory>(), session );
            Monitor = _scope.Find<DraftReviewMonitor>()!;
            Monitor.Published += () => Updates ++;
            _observation = session.ObserveChanges( deliver => deliver(), _ => _scope.OnChanged() );
        }

        internal DraftReviewMonitor Monitor { get; }

        internal int Updates { get; private set; }

        public void Dispose()
        {
            _observation.Dispose();
            _scope.Dispose();
        }
    }

    // #648 and #634: only the latest valid draft can update the validation status, with no committed edit.
    [ Fact( DisplayName = "Draft review replaces delayed analysis and clears stale results on invalid input" ) ]
    public async Task DraftReviewChanges()
    {
        await using var workspace = ModuleComposition.Build( new ServiceCollection(), [ new FindingsModule() ] );
        var session = await RegistrySession();
        var book = session.Project.After!;
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var committed = buffer.Draft;
        using MonitoredDrafts drafts = new( workspace, session );
        var monitor = drafts.Monitor;
        monitor.Delay = Timeout.InfiniteTimeSpan;
        session.UpdateDraft( buffer, committed.Replace( "universal", "first", StringComparison.Ordinal ) );
        var pending = monitor.Pending;
        Assert.True( !pending.IsCompleted && monitor.Current is null );
        monitor.Delay = TimeSpan.Zero;
        session.UpdateDraft( buffer, committed.Replace( "universal", "second", StringComparison.Ordinal ) );
        await Task.WhenAll( pending, monitor.Pending ).WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        Assert.True( drafts.Updates == 1 && monitor.Current?.Version == session.ChangeVersion );
        Assert.True( monitor.Current?.Validation.Version == session.ChangeVersion );
        session.UpdateDraft( buffer, "<html" );
        Assert.True( drafts.Updates == 1 && monitor.Current is null && buffer.Error is not null );
        Assert.True( ReferenceEquals( book, session.Project.After ) && book.GetDocumentSource( buffer.Path ) == committed && !session.CanUndo );
    }

    // #739 ("Update matches, counts and linked positions after a typing pause without manual refresh"; "Discard stale results after further input or a
    // book switch"; "Repeat after undo"). Between two pauses the comparison of the last one stays, so the marks do not go back while the reader types.
    [ Fact( DisplayName = "The workspace compares the drafts after every pause, keeps that comparison while the reader types and returns to the books after undo" ) ]
    public async Task ComparesDraftsAfterEveryPause()
    {
        await using var workspace = ModuleComposition.Build( new ServiceCollection(), [ new FindingsModule() ] );
        var analysis = workspace.GetRequiredService<ReviewAnalysis>();
        var session = await RegistrySession();
        session.SetBook( BookSide.Original, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        using MonitoredDrafts drafts = new( workspace, session );
        var monitor = drafts.Monitor;
        await AnalyzeAsync();
        var committed = analysis.Comparison!;
        Assert.True( ReferenceEquals( committed, monitor.Comparison ) && committed.Changes.Count == 0 && !monitor.ComparesDrafts );

        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        await TypeAsync( "first" );
        var first = monitor.Comparison!;
        Assert.Equal( ( true, "first", 1 ), ( monitor.ComparesDrafts, Assert.Single( first.Changes ).AfterText, drafts.Updates ) );

        // Further input makes the comparison old, but it stays until the next pause.
        monitor.Delay = Timeout.InfiniteTimeSpan;
        session.UpdateDraft( buffer, source.Replace( "universal", "second", StringComparison.Ordinal ) );
        Assert.True( ReferenceEquals( first, monitor.Comparison ) && monitor is { ComparesDrafts: false, Current: null } );
        monitor.Delay = TimeSpan.Zero;
        await TypeAsync( "third" );
        Assert.Equal( ( true, "third", 2 ), ( monitor.ComparesDrafts, Assert.Single( monitor.Comparison!.Changes ).AfterText, drafts.Updates ) );

        // Undo leaves no draft, so the comparison of the books applies again.
        session.UpdateDraft( buffer, source );
        await monitor.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        Assert.True( !session.HasDrafts && ReferenceEquals( committed, monitor.Comparison ) && !monitor.ComparesDrafts && drafts.Updates == 3 );

        // Other comparison options compare the books anew, and the drafts that wait with them.
        await TypeAsync( "fourth" );
        session.ChangeComparisonOptions( session.Project.Options with
        {
            IgnoreSoftHyphens = !session.Project.Options.IgnoreSoftHyphens
        } );
        await monitor.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        await AnalyzeAsync();
        Assert.True( ReferenceEquals( analysis.Comparison, monitor.Comparison ) && !ReferenceEquals( committed, monitor.Comparison ), "A comparison with other options stayed" );
        monitor.Renew();
        await monitor.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        Assert.Equal( ( true, "fourth", session.Project.Options ), ( monitor.ComparesDrafts, Assert.Single( monitor.Comparison!.Changes ).AfterText, monitor.Comparison.Options ) );

        // Another book replaces the comparison of the drafts, which were discarded before.
        session.UpdateDraft( buffer, source );
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        await monitor.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        await AnalyzeAsync();
        Assert.True( ReferenceEquals( analysis.Comparison, monitor.Comparison ) && monitor.Comparison!.Changes.Count == 0 && !monitor.ComparesDrafts );
        return;

        Task AnalyzeAsync() => analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: TestContext.Current.CancellationToken );

        Task TypeAsync( string word )
        {
            session.UpdateDraft( buffer, source.Replace( "universal", word, StringComparison.Ordinal ) );
            return monitor.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        }
    }

    // #648: the worker can finish after the document scope closes and a new view adopts the same session.
    [ Fact( DisplayName = "Closing a draft review during inspection keeps its result out of the new view" ) ]
    public async Task RetiredDraftReview()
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
            await started.Task.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
            first.Dispose();
        }
        finally
        {
            release.Set();
        }

        await old.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        Assert.True( stale == 0 && old.Current is null );
        using var next = new SessionScope<EditingSession>( factory, session );
        var adopted = next.Find<DraftReviewMonitor>()!;
        next.OnChanged();
        await adopted.Pending.WaitAsync( InspectionTimeout, TestContext.Current.CancellationToken );
        Assert.True( adopted.Current?.Version == session.ChangeVersion && stale == 0 && old.Current is null );
    }

    // #661 (review comment 7894523472: the host still cleared the analysis beside the scoped DraftReviewMonitor) and #648
    // ("activation/reset ... rules"): what a workspace analysed belongs to the document view that asked for it. A new
    // view starts without it, once; a change inside the view and the end of the view keep it.
    [ Fact( DisplayName = "A new document view starts without the previous view analysis and keeps its own until the next view" ) ]
    public async Task ViewStartsWithoutPreviousAnalysis()
    {
        await using var workspace = ModuleComposition.Build( new ServiceCollection(), [ new FindingsModule() ] );
        var factory = workspace.GetRequiredService<IServiceScopeFactory>();
        var analysis = workspace.GetRequiredService<ReviewAnalysis>();
        var session = await RegistrySession();
        await PrepareAsync();
        Assert.Equal( 1, analysis.ValidationRuns );
        using ( var first = new SessionScope<EditingSession>( factory, session ) )
        {
            await PrepareAsync();
            Assert.Equal( 2, analysis.ValidationRuns );
            first.OnChanged();
            await PrepareAsync();
            Assert.Equal( 2, analysis.ValidationRuns );
        }

        await PrepareAsync();
        Assert.Equal( 2, analysis.ValidationRuns );
        using var next = new SessionScope<EditingSession>( factory, session );
        await PrepareAsync();
        Assert.Equal( 3, analysis.ValidationRuns );
        return;

        async Task PrepareAsync() =>
            Assert.True( await analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
    }

    // #645 and #602: workers and snapshots belong to one workspace, including when the host supplies the worker.
    [ Fact( DisplayName = "Findings composition isolates workspaces and respects a supplied analysis worker" ) ]
    public async Task WorkspaceServices()
    {
        var module = new FindingsModule();
        var session = await RegistrySession();
        var services = new ServiceCollection();
        await using var second = ModuleComposition.Build( services, [ module ] );
        var registry = second.GetRequiredService<FindingsRegistry>();
        var analysis = second.GetRequiredService<ReviewAnalysis>();
        Assert.True( ReferenceEquals( registry, second.GetRequiredService<FindingsRegistry>() ) );
        Assert.True( ReferenceEquals( analysis, second.GetRequiredService<ReviewAnalysis>() ) );
        await using ( var first = ModuleComposition.Build( services, [ module ] ) )
        {
            var other = first.GetRequiredService<FindingsRegistry>();
            var worker = first.GetRequiredService<ReviewAnalysis>();
            Assert.True( !ReferenceEquals( worker, analysis ) && !ReferenceEquals( registry, other ) );
            Assert.True( await other.PrepareValidationAsync( worker, session, false, ct: TestContext.Current.CancellationToken ) );
            Assert.True( registry.Current( session, FindingSource.Validation ) is null );
        }

        Assert.True( await registry.PrepareValidationAsync( analysis, session, false, ct: TestContext.Current.CancellationToken ) );
        Assert.True( registry.Current( session, FindingSource.Validation ) is not null && services.Count == 0 );
        var supplied = new ReviewAnalysis( _ => [] );
        services.AddSingleton( _ => supplied );
        await using var custom = ModuleComposition.Build( services, [ module ] );
        Assert.True( ReferenceEquals( supplied, custom.GetServices<ReviewAnalysis>().Single() ) );
        HashSet<ModuleId> omitted = [ module.Descriptor.Id ];
        await using var disabled = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: omitted );
        Assert.True( disabled.GetService<FindingsRegistry>() is null && disabled.GetService<ReviewAnalysis>() is null );
    }

    // #602: a selection containing only IDs from another run must not signal a resolution or displace the live snapshot.
    [ Fact( DisplayName = "A superseded finding ID cannot publish a no-op correction" ) ]
    public async Task StaleResolution()
    {
        var session = await RegistrySession();
        var registry = new FindingsRegistry();
        var input = FindingsInput.Of( session );
        var old = Validated( registry.Begin( FindingSource.Validation, input ), "obsolete report" );
        Assert.True( registry.Publish( old ) );
        var current = Validated( registry.Begin( FindingSource.Validation, input ), "updated report" );
        Assert.True( registry.Publish( current ) );
        var changes = 0;
        registry.Changed += ( _, _ ) => changes ++;
        var stale = current.Resolve( [ old.Findings[ 0 ].Id ], FindingResolution.Ignored );
        Assert.False( registry.Revise( current, stale ), "An obsolete finding was reported as resolved" );
        Assert.True( changes == 0 && ReferenceEquals( current, registry.Current( session, FindingSource.Validation ) ) );
        var ignored = current.Resolve( [ current.Findings[ 0 ].Id ], FindingResolution.Ignored );
        Assert.True( registry.Revise( current, ignored ) && changes == 1 );
        Assert.True( !registry.Revise( ignored, ignored ) && changes == 1 );
    }

    private static async Task<EditingSession> RegistrySession()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        return session;
    }

    private static FindingsSnapshot Validated( FindingsRun run, string value ) => FindingsSnapshot.ForValidation( run, new( version: run.Input.DraftVersion, findings: [ new InspectionRow( InspectionRow.IssueCategory, "Rule", value, "book", InspectionRow.ErrorSeverity ) ] ) );
}
