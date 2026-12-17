using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Synchronization;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Localization;

namespace Vipl.BookProof.Review.Tests;

internal sealed partial class ReviewSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        // #656 and TD-67. A delayed automatic alignment must not replace a command result on the status bar.
        await Test( "Synchronization reports only manual results and updates the selected group without a PDF host",
            () =>
        {
            var session = new EditingSession();
            using var services = ModuleComposition.Build( new ServiceCollection(), [ new SynchronizationModule() ] );
            using var scope = new SessionScope<EditingSession>( services.GetRequiredService<IServiceScopeFactory>(), session );
            var cancellations = 0;
            var refreshes = 0;
            var companionUpdates = 0;
            var stops = 0;
            var status = "saved";
            var feedback = new SyncPresentation( scope.Find<SynchronizationSession>, () => cancellations ++, () => refreshes ++,
                () => companionUpdates ++, () => stops ++, message => status = message );
            feedback.ShowResult( "followed", false );
            Check( feedback.Detail == "followed" && status == "saved" );
            feedback.ShowResult( "aligned", true );
            Check( feedback.Detail == "aligned" && status == "aligned" );
            feedback.SelectMode( SynchronizationMode.Locked );
            Check( feedback.Detail == ReviewText.SyncAutomaticNavigation && session.Workspace.SyncScrolling );
            feedback.SelectGroup( SyncPanes.Books, _ => "books" );
            Check( cancellations == 2 && companionUpdates == 1 && !session.Workspace.FollowPdf );
            session.Workspace.SmoothSync = true;
            feedback.ToggleSmoothing( session.Workspace );
            Check( stops == 1 && refreshes == 5 && status == ReviewText.SmoothSyncOff );
            feedback.Clear();
            Check( feedback.Detail is null );
            return Task.CompletedTask;
        } );

        await SplitComparison();

        await SourceComparisons();

        await ReviewReportChecks();

        await FootnoteComparison();

        await ChangeClassification();

        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ReviewModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #647 and #656. Keep the Studio comparison check and verify the optional field without Shell.
        await Test( "Review progress disappears when the comparison is no longer active",
            () =>
        {
            var field = host.GetServices<StatusContribution>().Single( item => item.Id == "StudioStatusReviewed" );
            Check( field.Position == StatusPosition.BeforeMessage );
            Check( field.Read( new( null, ( 2, 7 ) ) ) == ControlsText.Format( ReviewText.StatusReviewedOfTotal, 2, 7 ) );
            Check( field.Read( new( "sr", null ) ) is null );
            return Task.CompletedTask;
        } );

        // #656. A refresh can lose an anchor in the same original. Opening another original is a new comparison.
        await WithQueue( "Review restores a change or reports the lost original anchor only in the same book",
            async ( _, session, queue ) =>
        {
            var current = queue.Comparison!;
            ComparisonSelection initial = new( null, null, null );
            Check( initial.Restore( session.Project, current ) == ( queue.Focus, false ) );
            ComparisonSelection previous = new( current, queue.Focus, session.Project.Before );
            Check( previous.Restore( session.Project, current ) == ( queue.Focus, false ) );
            var resolved = current with
            {
                Changes = []
            };
            Check( previous.Restore( session.Project, resolved ) is ( null, true ) );
            session.SetBook( BookSide.Original, await QueueBook( "replacement", "replacement" ) );
            Check( previous.Restore( session.Project, resolved ) is ( null, false ) );
        } );

        // #656. The evidence panel must distinguish a draft and stale PDF verification from a current decision.
        await WithQueue( "Committed evidence identifies excluded drafts and stale verification",
            ( _, _, queue ) =>
        {
            var evidence = ChangeEvidenceText.Describe( queue.Focus!, queue.Comparison!, true, null, true, "navigation" );
            Check( evidence.Contains( ReviewText.CommittedChangeDraftsExcluded, StringComparison.Ordinal ) );
            Check( evidence.Contains( ReviewText.ChangePdfVerificationStale, StringComparison.Ordinal ) );
            Check( evidence.EndsWith( "navigation", StringComparison.Ordinal ) );
            return Task.CompletedTask;
        } );

        // #324 and #646. A filter can keep its name and search text when another view skips a member of the pending queue.
        await WithQueue( "An approval cannot outlive its visible targets, filter, correction or comparison",
            async ( decisions, session, queue ) =>
        {
            var approval = decisions.Prepare( queue, ReviewBatchScope.VisibleQueue )!;
            Check( approval.Preview.Targets.Length == 2 );
            var first = queue.Visible.First();
            foreach ( var stale in new[]
            {
                queue with
                {
                    Visible = [ first ], VisibleCount = 1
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
                    Comparison = queue.Comparison! with
                {
                }
                }
            } )
            {
                Check( await decisions.AcceptAsync( approval, stale ) is null );
            }
            Check( session is { CanUndo: false, Project.Reviewed.Count: 0 } );
            Check( await decisions.AcceptAsync( approval, queue ) is { NewDecisions: 2 } );
            await session.UndoAsync();
            Check( session is { CanUndo: false, Project.Reviewed.Count: 0 } );
            Check( await decisions.AcceptAsync( approval, queue ) is null );
        } );

        // #324 and #646. A selection is intersected with the queue in display order. A different file needs fresh approval.
        await WithQueue( "A selected file and a selection never absorb hidden differences",
            async ( decisions, session, queue ) =>
        {
            var first = queue.Visible.First();
            var last = queue.Visible.Last();
            var file = decisions.Prepare( queue, ReviewBatchScope.SelectedFile )!;
            Check( file.Preview.Targets is [ var item ] && item.Change == first );
            Check( await decisions.AcceptAsync( file, queue with
            {
                Focus = last,
                Correction = last.AfterText
            } ) is null );

            var selected = queue with
            {
                Visible = [ first ],
                VisibleCount = 1,
                Selected = [ last, first ]
            };
            var approval = decisions.Prepare( selected, ReviewBatchScope.SelectedChanges )!;
            Check( approval.Preview.Targets is [ var target ] && target.Change == first );
            Check( await decisions.AcceptAsync( approval, queue with
            {
                Selected = [ last ]
            } ) is null );
            Check( await decisions.AcceptAsync( approval, selected ) is { NewDecisions: 1 } );
            Check( session.Project.Reviewed.SetEquals( [ first.Fingerprint ] ) );
        } );

        // #646 and #648. An empty filtered view can still review the entire book. Retired scopes cannot commit decisions.
        await WithQueue( "Whole book ignores the empty queue but refuses a retired scope",
            async ( decisions, session, queue ) =>
        {
            var empty = queue with
            {
                Visible = [],
                VisibleCount = 0,
                Focus = null
            };
            Check( decisions.Prepare( empty, ReviewBatchScope.VisibleQueue ) is null );
            var approval = decisions.Prepare( empty, ReviewBatchScope.WholeBook )!;
            Check( approval.Preview is { NewDecisions: 2, ExcludedChanges: 0 } );
            using var second = new SessionScope<EditingSession>( factory, session );
            Check( await second.Find<ReviewSession>()!.AcceptAsync( approval, queue ) is null );
            decisions.Dispose();
            Check( await decisions.AcceptAsync( approval, empty ) is null );
            Check( session is { CanUndo: false, Project.Reviewed.Count: 0 } );
        } );

        // #646, #632 and #324. A malformed draft blocks writing content, while accepting a decision remains available.
        await WithQueue( "Exact review commands distinguish decisions, corrections and selected scopes",
            async ( decisions, session, queue ) =>
        {
            List<ChangeReviewAction> actions = [];
            List<ReviewBatchScope> scopes = [];
            var current = queue;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ReviewCommands commands = new( () => decisions, () => current, key => "sr " + key );
            var ids = commands.Register( router,
                action =>
            {
                actions.Add( action );
                return Task.CompletedTask;
            },
                scope =>
            {
                scopes.Add( scope );
                return Task.CompletedTask;
            } );
            Check( ids.Length == 7 && !router.HasHandler( "accept-next" ) );
            Check( await router.ExecuteAsync( "batch-selected" ) == "sr ReviewBatchSelectChanges" );
            current = queue with
            {
                Selected = queue.Visible
            };
            foreach ( var id in new[]
            {
                "batch-selected", "accept-visible", "accept-file", "batch-whole-book", "restore", "apply-next"
            } )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            var buffer = session.Open( BookSide.Revision, "a.xhtml" );
            session.UpdateDraft( buffer, "<invalid" );
            Check( await router.ExecuteAsync( "restore" ) is not null );
            Check( await router.ExecuteAsync( "apply-next" ) is not null );
            Check( await router.ExecuteAsync( "accept" ) is null );
            decisions.Dispose();
            Check( await router.ExecuteAsync( "accept" ) == "sr SelectAVisibleChangeFirst" );
            Check( await router.ExecuteAsync( "accept-visible" ) == "sr NoChangesMatchTheCurrentFilters" );
            Check( actions is [ ChangeReviewAction.RestoreOriginal, ChangeReviewAction.ApplyCorrection, ChangeReviewAction.AcceptRevision ] );
            Check( scopes is [ ReviewBatchScope.SelectedChanges, ReviewBatchScope.VisibleQueue, ReviewBatchScope.SelectedFile, ReviewBatchScope.WholeBook ] );
        } );
        // #646 and #471. Changing one setting retains the rest of the comparison and never edits the draft.
        await WithQueue( "Comparison scope, granularity and normalization share the live settings and preserve the draft",
            async ( decisions, session, _ ) =>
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
                Check( session.Project.Options == options );
                // #656. Report the applied option in the module, including the new scope or granularity.
                var caption = ComparisonOptionsMenu.Applied( id, options );
                Check( id switch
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
            foreach ( var id in new[] { "ignore-whitespace", "ignore-soft-hyphens", "include-hidden" } )
            {
                Check( await router.ExecuteAsync( id ) is null && ComparisonCommands.IsChecked( session.Project.Options, id ) != ComparisonCommands.IsChecked( original, id ) );
            }
            Check( session.Project.Options == unnormalized );
            Check( await router.ExecuteAsync( "diff-granularity" ) is null );
            foreach ( var ( id, scope ) in new[]
            {
                ( "compare-notes", TextScope.Footnotes ), ( "compare-all", TextScope.All ), ( "compare-main", TextScope.MainText )
            } )
            {
                Check( await router.ExecuteAsync( id ) is null );
                Check( session.Project.Options == unnormalized with
                {
                    Scope = scope,
                    Granularity = DiffGranularity.Character
                } );
                Check( ComparisonCommands.IsChecked( session.Project.Options, id ) );
            }

            Check( applied.Distinct().Count() == 7 );
            Check( !router.HasHandler( "compare-all-other" ) && buffer is { Draft: "<pending", Modified: true } );
            decisions.Dispose();
            foreach ( var id in applied )
            {
                Check( await router.ExecuteAsync( id ) == "sr OpenAnOriginalAndRevisionToCompareContent" );
            }
        } );

        // #646 and #648. A delayed view refresh may finish in a different document or after another settings change.
        await WithQueue( "A retired comparison cannot publish an old options message after refresh",
            async ( decisions, session, _ ) =>
        {
            TaskCompletionSource refresh = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var current = decisions;
            var notified = false;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ComparisonCommands settings = new( () => current, key => key );
            settings.Register( router, () => refresh.Task, ( _, _ ) => notified = true );
            var pending = router.ExecuteAsync( "compare-notes" );
            Check( !pending.IsCompleted && session.Project.Options.Scope == TextScope.Footnotes );
            current = null;
            refresh.SetResult();
            Check( await pending is null && !notified );
        } );

        // #646 and #471. Absolute endpoints and relative steps differ when Ctrl-click cleared the selection.
        await WithQueue( "Visible navigation respects both endpoints and refuses an empty queue",
            async ( decisions, _, view ) =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ChangeQueueCommands commands = new( () => decisions, () => view, key => key );
            var status = "";
            var group = commands.Register( router, Select, ( message, _ ) => status = message, () =>
            {
            }, _ => Task.CompletedTask );
            Check( group.Length == 8 && !router.HasHandler( "next-extra" ) );
            var last = view.VisibleCount - 1;
            Check( last > 0 );
            foreach ( var ( id, index ) in new[]
            {
                ( "first-change", 0 ), ( "previous", last ), ( "next", 0 ), ( "last-change", last )
            } )
            {
                view = view with
                {
                    SelectedIndex = - 1
                };
                Check( await router.ExecuteAsync( id ) is null && view.SelectedIndex == index );
            }

            Check( await router.ExecuteAsync( "next" ) is null && status == "LastVisibleChange" );
            Check( await router.ExecuteAsync( "first-change" ) is null );
            Check( await router.ExecuteAsync( "previous" ) is null && status == "FirstVisibleChange" );
            view = view with
            {
                VisibleCount = 0,
                Focus = null,
                SelectedIndex = - 1,
                Visible = []
            };
            Check( await router.ExecuteAsync( "previous" ) == "NoChangesMatchTheCurrentFilters" );
            Check( await router.ExecuteAsync( "reviewed" ) == "SelectAVisibleChangeFirst" );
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

        // #646 and #648. A pending skip is a project edit. Publish the whole decision before notifying subscribers.
        await WithQueue( "Skipping and reopening a difference publish one consistent decision at a time",
            async ( decisions, session, view ) =>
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
            Check( await router.ExecuteAsync( "mark-unresolved" ) == "ChangeAlreadyUnresolved" );
            Check( await router.ExecuteAsync( "skip-change" ) is null );
            var remaining = view.Visible.Skip( 1 ).ToArray();
            Check( saved?.After( remaining, null ) == remaining.First() );
            Check( await router.ExecuteAsync( "reviewed" ) is null );
            Check( await router.ExecuteAsync( "skip-change" ) is null );
            Check( await router.ExecuteAsync( "mark-unresolved" ) is null );
            Check( changes.SequenceEqual( [ ( false, true ), ( true, false ), ( false, true ), ( false, false ) ] ) );
            var grouped = session.Workspace.GroupChangesByFile;
            Check( await router.ExecuteAsync( "group-changes-file" ) is null && session.Workspace.GroupChangesByFile != grouped );
            decisions.Dispose();
            Check( await router.ExecuteAsync( "skip-change" ) == "SelectAVisibleChangeFirst" && changes.Count == 4 );
        } );

        // #646 and #648. Do not replace newer settings when a native typography dialog finally closes.
        await WithQueue( "Typography requires Compare and a delayed edit cannot overwrite newer settings",
            async ( decisions, session, view ) =>
        {
            session.Workspace.Mode = WorkMode.Compare;
            var initial = session.Workspace.UniformComparison;
            TaskCompletionSource<UniformComparison?> dialog = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var router = Tools( decisions, () => view, edit: _ => dialog.Task, apply: settings =>
            {
                session.Workspace.UniformComparison = settings;
                return Task.CompletedTask;
            } );

            Check( await router.ExecuteAsync( "uniform-typography" ) is null );
            var next = session.Workspace.UniformComparison;
            Check( next.Enabled != initial.Enabled );
            var pending = router.ExecuteAsync( "uniform-typography-settings" );
            Check( !pending.IsCompleted && await router.ExecuteAsync( "uniform-typography" ) is null );
            Check( session.Workspace.UniformComparison == next );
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
            Check( await pending is null && session.Workspace.UniformComparison == zoomed );
            session.Workspace.Mode = WorkMode.Edit;
            Check( await router.ExecuteAsync( "uniform-typography" ) == "UniformTypographyRequiresCompare" );
            decisions.Dispose();
            Check( await router.ExecuteAsync( "uniform-typography-settings" ) == "OpenAnOriginalAndRevisionToCompareContent" );
        } );

        // #646 and #471. Source comparisons need committed books, classification and export need current evidence.
        await WithQueue( "Comparison tools distinguish stale evidence, active writes and source-only comparisons",
            async ( decisions, session, view ) =>
        {
            var writing = true;
            var shown = 0;
            var valid = () => false;
            var router = Tools( decisions,
                () => view,
                busy: () => writing,
                show: files =>
            {
                shown = files.Length;
                return Task.CompletedTask;
            },
                export: ( report, current ) =>
            {
                Check( report.Rows.Length == view.VisibleCount && current() );
                valid = current;
                return Task.CompletedTask;
            } );

            Check( await router.ExecuteAsync( "review-report" ) == "WaitForTheCurrentFileWriteToFinish" );
            writing = false;
            Check( await router.ExecuteAsync( "review-report" ) is null && valid() );
            view = view with
            {
                IsCurrent = false
            };
            Check( !valid() && await router.ExecuteAsync( "review-report" ) == "CompareBothBooksBeforeExportingTheReviewReport" );
            Check( await router.ExecuteAsync( "change-types" ) == "ChangeTypesStale" );
            Check( await router.ExecuteAsync( "source-diff" ) is null && shown == 2 );
            view = view with
            {
                IsCurrent = true
            };
            session.MarkReviewed( view.Focus!, true );
            Check( !valid() );
            view = view with
            {
                Comparison = null
            };
            Check( await router.ExecuteAsync( "change-types" ) == "ChangeTypesUnavailable" );
            decisions.Dispose();
            Check( await router.ExecuteAsync( "source-diff" ) == "OpenAnOriginalAndARevisionToCompareTheirSources" );
        } );

        return Complete();

        static Task<Book> QueueBook( string first, string last ) =>
            ChapterBook( ( "a.xhtml", $"<p>Alpha {first} end.</p>" ), ( "b.xhtml", $"<p>Beta {last} end.</p>" ) );

        static CommandRegistry<ICommandDeclaration> Tools( ReviewSession decisions,
            Func<ReviewQueue> current,
            Func<UniformComparison, Task<UniformComparison?>>? edit = null,
            Func<UniformComparison, Task>? apply = null,
            Func<bool>? busy = null,
            Func<ImmutableArray<SourceFileComparison>, Task>? show = null,
            Func<ComparisonReviewReport, Func<bool>, Task>? export = null )
        {
            ComparisonTools commands = new( () => decisions, current, key => key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            commands.Register( router,
                show ?? ( _ => throw new InvalidOperationException() ),
                () => throw new InvalidOperationException(),
                busy ?? ( () => false ),
                export ?? ( ( _, _ ) => throw new InvalidOperationException() ),
                edit ?? ( _ => throw new InvalidOperationException() ),
                apply ?? ( _ => throw new InvalidOperationException() ) );
            return router;
        }

        Task WithQueue( string name, Func<ReviewSession, EditingSession, ReviewQueue, Task> verify ) => Test( name,
            async () =>
        {
            var before = await QueueBook( "before", "before" );
            var after = await QueueBook( "revised", "new" );
            EditingSession session = new();
            session.SetBook( BookSide.Original, before );
            session.SetBook( BookSide.Revision, after );
            var comparison = Compare( before, after, session.Project.Options.Scope );
            var first = comparison.Changes.First();
            using var scope = new SessionScope<EditingSession>( factory, session );
            await verify( scope.Find<ReviewSession>()!,
                session,
                new( comparison, true, first, first.AfterText, 0, "", comparison.Changes.Count, comparison.Changes, [] ) );
        } );
    }
}
