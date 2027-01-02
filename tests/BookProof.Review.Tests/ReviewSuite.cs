using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Synchronization;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

public sealed partial class ReviewSuite() : ModuleBookFixture<ServiceProvider>( () => ModuleComposition.Build( new ServiceCollection(), [ new ReviewModule() ] ) )
{
    /// <summary>The chapter pair and its comparison with default options.</summary>
    private static async Task<( Book Before, Book After, Comparison Comparison )> ComparedChapters( string before, string after )
    {
        var ( original, revision ) = await ChapterPair( before, after );
        return ( original, revision, ComparisonEngine.Compare( original, revision, new() ) );
    }

    // #656. The differences menu keeps the batch separate and resolves localized labels when it is built.
    [ Fact ]
    public void ChangeMenuUsesCurrentLabels()
    {
        var commands = ChangeMenu.Commands( key => "sr " + key );
        Assert.Equal( [ "accept", "restore", "focus-correction", "skip-change", "mark-unresolved", null, "batch-selected" ],
            commands.Select( entry => entry?.Id ) );
        Assert.Equal( "sr RibbonConfirmChange", commands[ 0 ]?.Header );
        Assert.Equal( ReviewText.RestoreOriginal, commands[ 1 ]?.Header );
        Assert.Equal( "sr RibbonSelectedChanges", commands[ ^ 1 ]?.Header );
    }

    // #656, #667. Review observations and footnote pairing read the same default comparison.
    private static Comparison CompareBooks( Book before, Book after ) =>
        ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );

    private static void AssertNoReviewHistory( EditingSession session )
    {
        Assert.False( session.CanUndo );
        Assert.Empty( session.Project.Reviewed );
    }

    private static async Task AssertDisposedCommandAsync( ReviewSession decisions, CommandRegistry<ICommandDeclaration> router, string command, string expected )
    {
        decisions.Dispose();
        Assert.Equal( expected, await router.ExecuteAsync( command ) );
    }

    private IServiceScopeFactory Factory => Services.GetRequiredService<IServiceScopeFactory>();

    // #656 and TD-67. A delayed automatic alignment must not replace a command result on the status bar.
    [ Fact( DisplayName = "Synchronization reports only manual results and updates the selected group without a PDF host" ) ]
    public void ReportsManualSynchronization()
    {
        var session = new EditingSession();
        using var services = ModuleComposition.Build( new ServiceCollection(), [ new SynchronizationModule() ] );
        using var scope = new SessionScope<EditingSession>( services.GetRequiredService<IServiceScopeFactory>(), session );
        var cancellations = 0;
        var refreshes = 0;
        var companionUpdates = 0;
        var stops = 0;
        var status = "saved";
        var feedback = new SyncPresentation( scope.Find<SynchronizationSession>, () => cancellations ++, () => refreshes ++, () => companionUpdates ++, () => stops ++, message => status = message );
        feedback.ShowResult( "followed", false );
        Assert.True( feedback.Detail == "followed" && status == "saved" );
        feedback.ShowResult( "aligned", true );
        Assert.True( feedback.Detail == "aligned" && status == "aligned" );
        feedback.SelectMode( SynchronizationMode.Locked );
        Assert.True( feedback.Detail == ReviewText.SyncAutomaticNavigation && session.Workspace.SyncScrolling );
        feedback.SelectGroup( SyncPanes.Books, _ => "books" );
        Assert.True( cancellations == 2 && companionUpdates == 1 && !session.Workspace.FollowPdf );
        session.Workspace.SmoothSync = true;
        feedback.ToggleSmoothing( session.Workspace );
        Assert.True( stops == 1 && refreshes == 5 && status == ReviewText.SmoothSyncOff );
        feedback.Clear();
        Assert.True( feedback.Detail is null );
    }

    // #647 and #656. Keep the Studio comparison check and verify the optional field without Shell.
    [ Fact( DisplayName = "Review progress disappears when the comparison is no longer active" ) ]
    public void RetiresReviewProgress()
    {
        var field = Services.GetServices<StatusContribution>().Single( item => item.Id == "StudioStatusReviewed" );
        Assert.Equal( StatusPosition.BeforeMessage, field.Position );
        Assert.True( field.Read( new( null, ( 2, 7 ) ) ) == ControlsText.Format( ReviewText.StatusReviewedOfTotal, 2, 7 ) );
        Assert.True( field.Read( new( "sr", null ) ) is null );
    }

    // #656. A refresh can lose an anchor in the same original. Opening another original is a new comparison.
    [ Fact( DisplayName = "Review restores a change or reports the lost original anchor only in the same book" ) ]
    public async Task RestoresSelectedChange()
    {
        await WithQueue( async ( _, session, queue ) =>
        {
            var current = queue.Comparison!;
            ComparisonSelection initial = new( null, null, null );
            Assert.True( initial.Restore( session.Project, current ) == ( queue.Focus, false ) );
            ComparisonSelection previous = new( current, queue.Focus, session.Project.Before );
            Assert.True( previous.Restore( session.Project, current ) == ( queue.Focus, false ) );
            var resolved = current with
            {
                Changes = []
            };
            Assert.True( previous.Restore( session.Project, resolved ) is ( null, true ) );
            session.SetBook( BookSide.Original, await QueueBook( "replacement", "replacement" ) );
            Assert.True( previous.Restore( session.Project, resolved ) is ( null, false ) );
        } );
    }

    // #656. The evidence panel must distinguish a draft and stale PDF verification from a current decision.
    [ Fact( DisplayName = "Committed evidence identifies excluded drafts and stale verification" ) ]
    public async Task ExcludesCommittedEvidence()
    {
        await WithQueue( ( _, _, queue ) =>
        {
            var evidence = ChangeEvidenceText.Describe( queue.Focus!, queue.Comparison!, DraftCoverage.Waiting, null, true, "navigation" );
            Assert.Contains( ReviewText.CommittedChangeDraftsExcluded, evidence, StringComparison.Ordinal );
            Assert.Contains( ReviewText.ChangePdfVerificationStale, evidence, StringComparison.Ordinal );
            Assert.EndsWith( "navigation", evidence, StringComparison.Ordinal );
            return Task.CompletedTask;
        } );
    }

    // #324 and #646. A filter can keep its name and search text when another view skips a member of the pending queue.
    [ Fact( DisplayName = "An approval cannot outlive its visible targets, filter, correction or comparison" ) ]
    public async Task ExpiresStaleApproval()
    {
        await WithQueue( async ( decisions, session, queue ) =>
        {
            var approval = decisions.Prepare( queue, ReviewBatchScope.VisibleQueue )!;
            Assert.Equal( 2, approval.Preview.Targets.Length );
            var first = queue.Visible.First();
            foreach ( var stale in new[]
            {
                queue with
                {
                    Visible = [ first ],
                    VisibleCount = 1
                },
                queue with
                {
                    Visible = queue.Visible.Reverse()
                },
                queue with
                {
                    Filter = 2
                },
                queue with
                {
                    Query = "changed"
                },
                queue with
                {
                    Correction = "pending"
                },
                queue with
                {
                    IsCurrent = false
                },
                queue with
                {
                    Comparison = queue.Comparison!with
                    {
                    }
                }
            }

            )
            {
                Assert.True( await decisions.AcceptAsync( approval, stale, token: TestContext.Current.CancellationToken ) is null );
            }

            AssertNoReviewHistory( session );
            Assert.True( await decisions.AcceptAsync( approval, queue, token: TestContext.Current.CancellationToken ) is { NewDecisions: 2 } );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            AssertNoReviewHistory( session );
            Assert.Null( await decisions.AcceptAsync( approval, queue, token: TestContext.Current.CancellationToken ) );
        } );
    }

    // #324 and #646. A selection is intersected with the queue in display order. A different file needs fresh approval.
    [ Fact( DisplayName = "A selected file and a selection never absorb hidden differences" ) ]
    public async Task LimitsSelectedScope()
    {
        await WithQueue( async ( decisions, session, queue ) =>
        {
            var first = queue.Visible.First();
            var last = queue.Visible.Last();
            var file = decisions.Prepare( queue, ReviewBatchScope.SelectedFile )!;
            Assert.True( file.Preview.Targets is [ var item ] && item.Change == first );
            Assert.True( await decisions.AcceptAsync( file, queue with
            {
                Focus = last,
                Correction = last.AfterText
            }, token: TestContext.Current.CancellationToken ) is null );
            var selected = queue with
            {
                Visible = [ first ],
                VisibleCount = 1,
                Selected = [ last, first ]
            };
            var approval = decisions.Prepare( selected, ReviewBatchScope.SelectedChanges )!;
            Assert.True( approval.Preview.Targets is [ var target ] && target.Change == first );
            Assert.True( await decisions.AcceptAsync( approval, queue with
            {
                Selected = [ last ]
            }, token: TestContext.Current.CancellationToken ) is null );
            Assert.True( await decisions.AcceptAsync( approval, selected, token: TestContext.Current.CancellationToken ) is { NewDecisions: 1 } );
            Assert.True( session.Project.Reviewed.SetEquals( [ first.Fingerprint ] ) );
        } );
    }

    // #646 and #648. An empty filtered view can still review the entire book. Retired scopes cannot commit decisions.
    [ Fact( DisplayName = "Whole book ignores the empty queue but refuses a retired scope" ) ]
    public async Task RetiresWholeBookScope()
    {
        await WithQueue( async ( decisions, session, queue ) =>
        {
            var empty = queue with
            {
                Visible = [],
                VisibleCount = 0,
                Focus = null
            };
            Assert.True( decisions.Prepare( empty, ReviewBatchScope.VisibleQueue ) is null );
            var approval = decisions.Prepare( empty, ReviewBatchScope.WholeBook )!;
            Assert.True( approval.Preview is { NewDecisions: 2, ExcludedChanges: 0 } );
            using var second = new SessionScope<EditingSession>( Factory, session );
            Assert.True( await second.Find<ReviewSession>()!.AcceptAsync( approval, queue, token: TestContext.Current.CancellationToken ) is null );
            decisions.Dispose();
            Assert.True( await decisions.AcceptAsync( approval, empty, token: TestContext.Current.CancellationToken ) is null );
            Assert.True( session is { CanUndo: false, Project.Reviewed.Count: 0 } );
        } );
    }

    // #646, #632 and #324. A malformed draft blocks writing content, while accepting a decision remains available.
    [ Fact( DisplayName = "Exact review commands distinguish decisions, corrections and selected scopes" ) ]
    public async Task RoutesReviewCommands()
    {
        await WithQueue( async ( decisions, session, queue ) =>
        {
            List<ChangeReviewAction> actions = [];
            List<ReviewBatchScope> scopes = [];
            var current = queue;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ReviewCommands commands = new( () => decisions, () => current, key => "sr " + key );
            var ids = commands.Register( router, action =>
            {
                actions.Add( action );
                return Task.CompletedTask;
            }, scope =>
            {
                scopes.Add( scope );
                return Task.CompletedTask;
            } );
            Assert.True( ids.Length == 7 && !router.HasHandler( "accept-next" ) );
            Assert.Equal( "sr ReviewBatchSelectChanges", await router.ExecuteAsync( "batch-selected" ) );
            current = queue with
            {
                Selected = queue.Visible
            };
            foreach ( var id in new[]
            {
                "batch-selected",
                "accept-visible",
                "accept-file",
                "batch-whole-book",
                "restore",
                "apply-next"
            }

            )
            {
                Assert.True( await router.ExecuteAsync( id ) is null );
            }

            var buffer = session.Open( BookSide.Revision, "a.xhtml" );
            session.UpdateDraft( buffer, "<invalid" );
            Assert.True( await router.ExecuteAsync( "restore" ) is not null );
            Assert.True( await router.ExecuteAsync( "apply-next" ) is not null );
            Assert.True( await router.ExecuteAsync( "accept" ) is null );
            decisions.Dispose();
            Assert.Equal( "sr SelectAVisibleChangeFirst", await router.ExecuteAsync( "accept" ) );
            Assert.Equal( "sr NoChangesMatchTheCurrentFilters", await router.ExecuteAsync( "accept-visible" ) );
            Assert.True( actions is [ ChangeReviewAction.RestoreOriginal, ChangeReviewAction.ApplyCorrection, ChangeReviewAction.AcceptRevision ] );
            Assert.True( scopes is [ ReviewBatchScope.SelectedChanges, ReviewBatchScope.VisibleQueue, ReviewBatchScope.SelectedFile, ReviewBatchScope.WholeBook ] );
        } );
    }

    // #646 and #471. Changing one setting retains the rest of the comparison and never edits the draft.
    [ Fact( DisplayName = "Comparison scope, granularity and normalization share the live settings and preserve the draft" ) ]
    public async Task PreservesComparisonDraft()
    {
        await WithQueue( async ( decisions, session, _ ) =>
        {
            var buffer = session.Open( BookSide.Revision, "a.xhtml" );
            session.UpdateDraft( buffer, "<pending" );
            var original = session.Project.Options;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<string> applied = [];
            ComparisonCommands settings = new( () => decisions, key => "sr " + key );
            settings.Register( router,
                () => Task.CompletedTask,
                ( id, options ) =>
            {
                Assert.True( session.Project.Options == options );
                // #656. Report the applied option in the module, including the new scope or granularity.
                var caption = ComparisonOptionsMenu.Applied( id, options );
                Assert.True( id switch
                {
                    ComparisonCommands.Granularity => caption.Contains( options.Granularity == DiffGranularity.Word ? ReviewText.DiffGranularityWords : ReviewText.DiffGranularityCharacters, StringComparison.Ordinal ),
                    ComparisonCommands.Whitespace or ComparisonCommands.Hyphens or ComparisonCommands.Hidden => caption == ReviewText.ComparisonOptionsUpdatedCommittedSourcesDraftsRetained,
                    _ => caption.Contains( ChangeTypeText.Scope( options.Scope ), StringComparison.Ordinal )
                } );
                applied.Add( id );
            } );
            var unnormalized = original with
            {
                IgnoreWhitespace = false,
                IgnoreSoftHyphens = false,
                IncludeHidden = true
            };
            foreach ( var id in new[] { "ignore-whitespace", "ignore-soft-hyphens", "include-hidden" }

            )
            {
                Assert.True( await router.ExecuteAsync( id ) is null
                    && ComparisonCommands.IsChecked( session.Project.Options, id ) != ComparisonCommands.IsChecked( original, id ) );
            }

            Assert.True( session.Project.Options == unnormalized );
            Assert.True( await router.ExecuteAsync( "diff-granularity" ) is null );
            foreach ( var ( id, scope ) in new[]
            {
                ( "compare-notes", TextScope.Footnotes ),
                ( "compare-all", TextScope.All ),
                ( "compare-main", TextScope.MainText )
            }

            )
            {
                Assert.True( await router.ExecuteAsync( id ) is null );
                Assert.True( session.Project.Options == unnormalized with
                {
                    Scope = scope,
                    Granularity = DiffGranularity.Character
                } );
                Assert.True( ComparisonCommands.IsChecked( session.Project.Options, id ) );
            }

            Assert.Equal( 7, applied.Distinct().Count() );
            Assert.True( !router.HasHandler( "compare-all-other" ) && buffer is { Draft: "<pending", Modified: true } );
            decisions.Dispose();
            foreach ( var id in applied )
            {
                Assert.Equal( "sr OpenAnOriginalAndRevisionToCompareContent", await router.ExecuteAsync( id ) );
            }
        } );
    }

    // #646 and #648. A delayed view refresh may finish in a different document or after another settings change.
    [ Fact( DisplayName = "A retired comparison cannot publish an old options message after refresh" ) ]
    public async Task RetiresOptionsMessage()
    {
        await WithQueue( async ( decisions, session, _ ) =>
        {
            TaskCompletionSource refresh = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var current = decisions;
            var notified = false;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ComparisonCommands settings = new( () => current, key => key );
            settings.Register( router, () => refresh.Task, ( _, _ ) => notified = true );
            var pending = router.ExecuteAsync( "compare-notes" );
            Assert.True( !pending.IsCompleted && session.Project.Options.Scope == TextScope.Footnotes );
            current = null;
            refresh.SetResult();
            Assert.True( await pending is null && !notified );
        } );
    }

    // #646 and #471. Absolute endpoints and relative steps differ when Ctrl-click cleared the selection.
    [ Fact( DisplayName = "Visible navigation respects both endpoints and refuses an empty queue" ) ]
    public async Task NavigatesVisibleEndpoints()
    {
        await WithQueue( async ( decisions, _, view ) =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ChangeQueueCommands commands = new( () => decisions, () => view, key => key );
            var status = "";
            var group = commands.Register( router, Select, ( message, _ ) => status = message, () =>
            {
            }, _ => Task.CompletedTask );
            Assert.True( group.Length == 8 && !router.HasHandler( "next-extra" ) );
            var last = view.VisibleCount - 1;
            Assert.True( last > 0 );
            foreach ( var ( id, index ) in new[]
            {
                ( "first-change", 0 ),
                ( "previous", last ),
                ( "next", 0 ),
                ( "last-change", last )
            }

            )
            {
                view = view with
                {
                    SelectedIndex = - 1
                };
                Assert.True( await router.ExecuteAsync( id ) is null && view.SelectedIndex == index );
            }

            Assert.True( await router.ExecuteAsync( "next" ) is null && status == "LastVisibleChange" );
            Assert.True( await router.ExecuteAsync( "first-change" ) is null );
            Assert.True( await router.ExecuteAsync( "previous" ) is null && status == "FirstVisibleChange" );
            view = view with
            {
                VisibleCount = 0,
                Focus = null,
                SelectedIndex = - 1,
                Visible = []
            };
            Assert.Equal( "NoChangesMatchTheCurrentFilters", await router.ExecuteAsync( "previous" ) );
            Assert.Equal( "SelectAVisibleChangeFirst", await router.ExecuteAsync( "reviewed" ) );
            return;
            Task Select( int index )
            {
                view = view with
                {
                    SelectedIndex = index
                };
                return Task.CompletedTask;
            }
        } );
    }

    // #646 and #648. A pending skip is a project edit. Publish the whole decision before notifying subscribers.
    [ Fact( DisplayName = "Skipping and reopening a difference publish one consistent decision at a time" ) ]
    public async Task PublishesConsistentDecisions()
    {
        await WithQueue( async ( decisions, session, view ) =>
        {
            var key = view.Focus!.Fingerprint;
            List<( bool Reviewed, bool Skipped )> changes = [];
            session.Changed += ( _, _ ) => changes.Add( ( session.Project.Reviewed.Contains( key ), session.Workspace.SkippedChanges.Contains( key ) ) );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ChangeQueueCommands commands = new( () => decisions, () => view, name => name );
            ReviewQueueCursor? saved = null;
            commands.Register( router, _ => Task.CompletedTask, ( _, _ ) =>
            {
            }, () =>
            {
            }, cursor =>
            {
                saved = cursor;
                return Task.CompletedTask;
            } );
            Assert.Equal( "ChangeAlreadyUnresolved", await router.ExecuteAsync( "mark-unresolved" ) );
            Assert.True( await router.ExecuteAsync( "skip-change" ) is null );
            var remaining = view.Visible.Skip( 1 ).ToArray();
            Assert.True( saved?.After( remaining, null ) == remaining.First() );
            Assert.True( await router.ExecuteAsync( "reviewed" ) is null );
            Assert.True( await router.ExecuteAsync( "skip-change" ) is null );
            Assert.True( await router.ExecuteAsync( "mark-unresolved" ) is null );
            Assert.True( changes.SequenceEqual( [ ( false, true ), ( true, false ), ( false, true ), ( false, false ) ] ) );
            var grouped = session.Workspace.GroupChangesByFile;
            Assert.True( await router.ExecuteAsync( "group-changes-file" ) is null && session.Workspace.GroupChangesByFile != grouped );
            decisions.Dispose();
            Assert.True( await router.ExecuteAsync( "skip-change" ) == "SelectAVisibleChangeFirst" && changes.Count == 4 );
        } );
    }

    // #646 and #648. Do not replace newer settings when a native typography dialog finally closes.
    [ Fact( DisplayName = "Typography requires Compare and a delayed edit cannot overwrite newer settings" ) ]
    public async Task RejectsDelayedTypographyEdits()
    {
        await WithQueue( async ( decisions, session, view ) =>
        {
            session.Workspace.Mode = WorkMode.Compare;
            var initial = session.Workspace.UniformComparison;
            TaskCompletionSource<UniformComparison?> dialog = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var router = Tools( new ToolsHost( decisions, session, view )
            {
                Edit = _ => dialog.Task
            } );
            Assert.True( await router.ExecuteAsync( "uniform-typography" ) is null );
            var next = session.Workspace.UniformComparison;
            Assert.True( next.Enabled != initial.Enabled );
            var pending = router.ExecuteAsync( "uniform-typography-settings" );
            Assert.True( !pending.IsCompleted && await router.ExecuteAsync( "uniform-typography" ) is null );
            Assert.True( session.Workspace.UniformComparison == next );
            // The command router serializes actions. The zoom slider still writes presentation settings directly.
            var zoomed = next with
            {
                Zoom = 1.25
            };
            session.Workspace.UniformComparison = zoomed;
            dialog.SetResult( next with
            {
                PointSize = 22
            } );
            Assert.True( await pending is null && session.Workspace.UniformComparison == zoomed );
            session.Workspace.Mode = WorkMode.Edit;
            Assert.Equal( "UniformTypographyRequiresCompare", await router.ExecuteAsync( "uniform-typography" ) );
            await AssertDisposedCommandAsync( decisions, router, "uniform-typography-settings", "OpenAnOriginalAndRevisionToCompareContent" );
        } );
    }

    // #397 (f67e8617f) and #646. The roles of the compared texts stay; only their order changes. Turning uniform typography off also
    // forgets its shared width and scale (#352, #581).
    [ Fact( DisplayName = "Swapping the compared texts changes their order only and needs both books" ) ]
    public async Task SwapsComparedTexts()
    {
        await WithQueue( async ( decisions, session, view ) =>
        {
            const string swap = "swap-text-panes";
            const string uniform = "uniform-typography";
            ToolsHost host = new( decisions, session, view );
            var router = Tools( host );
            var state = session.Workspace;
            var side = state.ActiveSide;
            var version = session.ChangeVersion;
            Assert.True( await router.ExecuteAsync( swap ) is null && state.TextPanesSwapped );
            Assert.True( await router.ExecuteAsync( swap ) is null && !state.TextPanesSwapped );
            Assert.True( state.ActiveSide == side && session.ChangeVersion == version );
            state.Mode = WorkMode.Compare;
            state.UniformComparison = state.UniformComparison with
            {
                Enabled = false
            };
            Assert.True( await router.ExecuteAsync( uniform ) is null && state.UniformComparison.Enabled && host.UniformResets == 0 );
            Assert.True( await router.ExecuteAsync( uniform ) is null && !state.UniformComparison.Enabled && host.UniformResets == 1 );
            await AssertDisposedCommandAsync( decisions, router, swap, "OpenAnOriginalAndRevisionToCompareContent" );
        } );
    }

    // #741. The preview distinguishes a filtered queue from the whole comparison and makes excluded drafts explicit.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task ExportsChosenReviewScope( bool visibleOnly )
    {
        await WithQueue( async ( decisions, session, view ) =>
        {
            var change = view.Visible.Last();
            session.MarkReviewed( change, true );
            var buffer = session.Open( BookSide.Revision, "a.xhtml" );
            session.UpdateDraft( buffer, "<pending" );
            var filtered = view with
            {
                Focus = change,
                Query = change.AfterText,
                Visible = [ change ],
                VisibleCount = 1
            };
            ReviewReportPreview? shown = null;
            ToolsHost host = new( decisions, session, filtered )
            {
                Preview = preview =>
                {
                    shown = preview;
                    return visibleOnly;
                },
                Pick = () => "review.json"
            };
            Assert.Null( await Tools( host ).ExecuteAsync( "review-report" ) );
            Assert.NotNull( shown );
            Assert.True( shown.HasDrafts );
            Assert.Equal( view.Visible.Select( item => item.Fingerprint ), shown.All.Rows.Select( row => row.Id ) );
            Assert.Equal( view.VisibleCount - 1, shown.All.Unresolved );
            Assert.Equal( change.Fingerprint, Assert.Single( shown.Visible.Rows ).Id );
            Assert.Equal( 1, shown.Visible.Reviewed );
            Assert.Equal( 0, shown.Visible.Unresolved );
            var expected = visibleOnly ? shown.Visible : shown.All;
            var written = Assert.Single( host.Reports );
            Assert.Equal<ComparisonReviewRow>( expected.Rows, written.Rows );
            Assert.Equal( expected.Unresolved, written.Unresolved );
            Assert.Equal( ControlsText.Format( ReviewText.ReviewReportExported, written.Rows.Length, written.Unresolved, 1, 0, 0 ), Assert.Single( host.Log ) );
            Assert.True( buffer is { Modified: true, Draft: "<pending" } );
        } );
    }

    // #741. A filter can change while the preview is open without changing the book, comparison or visible count.
    [ Fact ]
    public async Task CancelledOrStaleReviewPreviewSkipsPicker()
    {
        await WithQueue( async ( decisions, session, view ) =>
        {
            ToolsHost host = new( decisions, session, view )
            {
                Preview = _ => null,
                Pick = () => throw new InvalidOperationException( "A cancelled or stale preview cannot choose a file" )
            };
            var router = Tools( host );
            Assert.Null( await router.ExecuteAsync( "review-report" ) );
            Assert.Empty( host.Log );
            host.Preview = _ =>
            {
                host.View = view with
                {
                    Filter = 2
                };
                return true;
            };
            Assert.Null( await router.ExecuteAsync( "review-report" ) );
            Assert.Equal( ReviewText.ReviewReportComparisonChanged, Assert.Single( host.Log ) );
            Assert.Empty( host.Reports );
        } );
    }

    // #646 and #471. Source comparisons need committed books, classification and export need current evidence. A report captured before
    // the comparison changed is not written (#325). #581 moved that refusal and the report's result here from the window.
    [ Fact( DisplayName = "Comparison tools distinguish stale evidence, active writes and source-only comparisons" ) ]
    public async Task ValidatesComparisonTools()
    {
        await WithQueue( async ( decisions, session, view ) =>
        {
            ToolsHost host = new( decisions, session, view )
            {
                Writing = true
            };
            var router = Tools( host );
            Assert.Equal( "WaitForTheCurrentFileWriteToFinish", await router.ExecuteAsync( "review-report" ) );
            host.Writing = false;
            Assert.True( await router.ExecuteAsync( "review-report" ) is null && host.Log.Count == 0 );
            Assert.Equal( [ ControlsText.Format( ReviewText.ReviewReportExported, view.VisibleCount, view.VisibleCount, 0, 0, 0 ) ], await ExportAsync() );
            Assert.Equal( [ ReviewText.ReviewReportComparisonChanged ],
                await ExportAsync( () => host.View = view with
                {
                    IsCurrent = false
                } ) );
            Assert.Equal( "CompareBothBooksBeforeExportingTheReviewReport", await router.ExecuteAsync( "review-report" ) );
            Assert.Equal( "ChangeTypesStale", await router.ExecuteAsync( "change-types" ) );
            Assert.True( await router.ExecuteAsync( "source-diff" ) is null );
            Assert.Equal( [ ControlsText.Format( ReviewText.SourceFilesDiffer, 2 ), "2 sources" ], TakeShown( host.Log ) );
            host.View = view;
            Assert.Equal( [ ReviewText.ReviewReportComparisonChanged ], await ExportAsync( () => session.MarkReviewed( view.Focus!, true ) ) );
            host.View = view with
            {
                Comparison = null
            };
            Assert.Equal( "ChangeTypesUnavailable", await router.ExecuteAsync( "change-types" ) );
            await AssertDisposedCommandAsync( decisions, router, "source-diff", "OpenAnOriginalAndARevisionToCompareTheirSources" );
            return;

            async Task<string[]> ExportAsync( Action? meanwhile = null )
            {
                host.Pick = () =>
                {
                    meanwhile?.Invoke();
                    return "review.json";
                };
                Assert.True( await router.ExecuteAsync( "review-report" ) is null );
                return TakeShown( host.Log );
            }
        } );
    }

    private static Task<Book> QueueBook( string first, string last ) => ChapterBook( ( "a.xhtml", $"<p>Alpha {first} end.</p>" ), ( "b.xhtml", $"<p>Beta {last} end.</p>" ) );

    private static CommandRegistry<ICommandDeclaration> Tools( IComparisonToolsHost host )
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        new ComparisonTools( host, key => key ).Register( router );
        return router;
    }

    // #646 and #581. The comparison commands ask the window for its queue, dialogs and files. The log keeps what it would show.
    private sealed class ToolsHost( ReviewSession decisions, EditingSession session, ReviewQueue view ) : IComparisonToolsHost
    {
        public ReviewQueue View { get; set; } = view;

        public Func<string?> Pick { get; set; } = () => null;

        public Func<ReviewReportPreview, bool?> Preview { get; set; } = _ => false;

        public List<ComparisonReviewReport> Reports { get; } = [];

        public Func<UniformComparison, Task<UniformComparison?>> Edit { get; init; } = _ => throw new InvalidOperationException();

        public List<string> Log { get; } = [];

        public ReviewSession Decisions => decisions;

        public bool Writing { get; set; }

        public ReviewQueue Queue() => View;

        public Task ShowSourcesAsync( ImmutableArray<SourceFileComparison> files )
        {
            Report( files.Length + " sources" );
            return Task.CompletedTask;
        }

        public Task ShowTypesAsync() => throw new InvalidOperationException();

        public Task<bool?> PreviewReportAsync( ReviewReportPreview preview ) => Task.FromResult( Preview( preview ) );

        public Task<string?> PickReportAsync() => Task.FromResult( Pick() );

        public Task WriteReportAsync( ComparisonReviewReport report, string path, string written )
        {
            Reports.Add( report );
            Report( written );
            return Task.CompletedTask;
        }

        public Task<UniformComparison?> EditAsync( UniformComparison settings ) => Edit( settings );

        public Task ChangeViewAsync( Action<WorkspaceState> change )
        {
            change( session.Workspace );
            return Task.CompletedTask;
        }

        public void ResetUniformLayout() => UniformResets ++;

        internal int UniformResets { get; private set; }

        public void Report( string message ) => Log.Add( message );
    }

    private async Task WithQueue( Func<ReviewSession, EditingSession, ReviewQueue, Task> verify )
    {
        var before = await QueueBook( "before", "before" );
        var after = await QueueBook( "revised", "new" );
        EditingSession session = new();
        session.SetBook( BookSide.Original, before );
        session.SetBook( BookSide.Revision, after );
        var comparison = Compare( before, after, session.Project.Options.Scope );
        var first = comparison.Changes.First();
        using var scope = new SessionScope<EditingSession>( Factory, session );
        await verify( scope.Find<ReviewSession>()!,
            session,
            new( comparison, true, first, first.AfterText, 0, "", comparison.Changes.Count, comparison.Changes, [] ) );
    }
}
