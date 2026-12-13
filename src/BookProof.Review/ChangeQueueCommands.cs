using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using QueueEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Review;

/// <summary>Commands navigate the visible order. Decisions belong to the current book, regardless of view.</summary>
public sealed class ChangeQueueCommands( Func<ReviewSession?> current, Func<ReviewQueue> queue, Func<string, string> text )
{
    private const string Group = "group-changes-file";
    private const string First = "first-change";
    private const string Last = "last-change";
    public const string Previous = "previous";
    public const string Next = "next";
    private const string Reviewed = "reviewed";
    private const string Skip = "skip-change";
    private const string Unresolved = "mark-unresolved";

    public static ImmutableArray<QueueEntry> Grouping { get; } = [
        ( Group, "ToggleChangesGroupingByFile", "filter" )
    ];

    public static ImmutableArray<QueueEntry> Navigation { get; } = [
        ( Previous, "PreviousChange", "previous" ),
        ( Next, "NextChange", "next" ),
        ( Reviewed, "ToggleReviewedStatus", "reviewed" )
    ];

    public static ImmutableArray<QueueEntry> Skipping { get; } = [
        ( Skip, "RibbonSkipChange", "next" )
    ];

    public static ImmutableArray<QueueEntry> Reset { get; } = [
        ( Unresolved, "RibbonMarkUnresolved", "undo" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<int, Task> select, Action<string, int?> status,
        Action regroup, Func<ReviewQueueCursor?, Task> refresh )
        where T : ICommandDeclaration
    {
        return router.RegisterGroup( () =>
        {
            router.Register( Group, () =>
            {
                if ( current()?.Workspace is not { } workspace )
                    return;
                workspace.GroupChangesByFile = !workspace.GroupChangesByFile;
                regroup();
            } );
            router.Register( First, () => MoveAsync( First ), Empty );
            router.Register( Last, () => MoveAsync( Last ), Empty );
            router.Register( Previous, () => MoveAsync( Previous ), Empty );
            router.Register( Next, () => MoveAsync( Next ), Empty );
            router.Register( Reviewed, () => DecideAsync( Reviewed ), NoSelection );
            router.Register( Skip, () => DecideAsync( Skip ), NoSelection );
            router.Register( Unresolved, () => DecideAsync( Unresolved ), AlreadyUnresolved );
        } );

        Task MoveAsync( string id )
        {
            var view = queue();
            var last = view.VisibleCount - 1;
            var index = view.SelectedIndex;
            var target = id switch
            {
                First => 0,
                Last => last,
                Previous => index < 0 ? last : Math.Max( 0, index - 1 ),
                _ => Math.Min( last, index + 1 )
            };
            if ( target != index )
                return select( target );
            status( id is First or Previous ? text( "FirstVisibleChange" ) : text( "LastVisibleChange" ), null );
            return Task.CompletedTask;
        }

        async Task DecideAsync( string id )
        {
            var view = queue();
            if ( current()?.ComparisonSession is not { } session || view.Focus is not { } change )
                return;
            var cursor = id == Skip ? ReviewQueueCursor.Capture( view.Visible, change ) : null;
            var skipped = session.Workspace.SkippedChanges;
            var key = change.Fingerprint;
            var reviewed = session.Project.Reviewed.Contains( key );
            if ( id != Skip )
            {
                skipped.Remove( key );
                session.MarkReviewed( change, id == Reviewed && !reviewed );
            }
            else if ( reviewed || !skipped.Contains( key ) )
            {
                skipped.Remove( key );
                skipped.Add( key );
                session.MarkReviewed( change, false );
            }
            await refresh( cursor );
            if ( id != Reviewed && ReferenceEquals( session, current()?.ComparisonSession ) && ReferenceEquals( view.Comparison, queue().Comparison ) )
            {
                status( id == Skip ? text( "ChangeSkipped" ) : text( "ChangeMarkedUnresolved" ), change.Number );
            }
        }
    }

    private string? Empty() => current() is { Active: true } && queue().VisibleCount > 0 ? null : text( "NoChangesMatchTheCurrentFilters" );

    private string? NoSelection() => current()?.ComparisonSession is null || queue().Focus is null ? text( "SelectAVisibleChangeFirst" ) : null;

    private string? AlreadyUnresolved()
    {
        if ( current()?.ComparisonSession is not { } session || queue().Focus is not { } change )
            return text( "SelectAVisibleChangeFirst" );
        var key = change.Fingerprint;
        return session.Project.Reviewed.Contains( key ) || session.Workspace.SkippedChanges.Contains( key ) ? null : text( "ChangeAlreadyUnresolved" );
    }
}
