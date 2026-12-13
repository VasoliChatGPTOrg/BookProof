using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Accept records a decision. Restore and Apply also change content and must respect the revision draft policy.</summary>
public sealed class ReviewCommands( Func<ReviewSession?> current, Func<ReviewQueue> queue, Func<string, string> text )
{
    private const string Accept = "accept";
    private const string Restore = "restore";
    private const string Apply = "apply-next";
    private const string File = "accept-file";
    private const string Visible = "accept-visible";
    private const string Selected = "batch-selected";
    private const string WholeBook = "batch-whole-book";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Acceptance { get; } = [
        ( Accept, "AcceptSelectedRevision", "accept" ),
        ( File, "AcceptVisibleInFile", "accept" ),
        ( Visible, "AcceptVisibleQueue", "accept" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Corrections { get; } = [
        ( Restore, "RestoreOriginalTextForSelectedChange", "restore" ),
        ( Apply, "ApplyCorrectionAndNext", "apply-next" )
    ];

    public static ImmutableArray<( string Id, string TitleKey )> Selection { get; } = [
        ( Selected, "RibbonReviewSelectedChanges" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<ChangeReviewAction, Task> apply, Func<ReviewBatchScope, Task> batch )
        where T : ICommandDeclaration
    {
        return router.RegisterGroup( () =>
        {
            router.Register( Accept, () => apply( ChangeReviewAction.AcceptRevision ), SelectionUnavailable );
            router.Register( Restore, () => apply( ChangeReviewAction.RestoreOriginal ), CorrectionUnavailable );
            router.Register( Apply, () => apply( ChangeReviewAction.ApplyCorrection ), CorrectionUnavailable );
            router.Register( File, () => batch( ReviewBatchScope.SelectedFile ), () => BatchUnavailable( ReviewBatchScope.SelectedFile ) );
            router.Register( Visible, () => batch( ReviewBatchScope.VisibleQueue ), () => BatchUnavailable( ReviewBatchScope.VisibleQueue ) );
            router.Register( Selected, () => batch( ReviewBatchScope.SelectedChanges ), () => BatchUnavailable( ReviewBatchScope.SelectedChanges ) );
            // Retain the existing whole-book invocation outside the palette.
            router.Register( WholeBook, () => batch( ReviewBatchScope.WholeBook ), () => BatchUnavailable( ReviewBatchScope.WholeBook ) );
        } );
    }

    private string? SelectionUnavailable() => current() is not { Active: true } || queue().Focus is null ? text( "SelectAVisibleChangeFirst" ) : null;

    private string? CorrectionUnavailable() => SelectionUnavailable() ?? current()?.CorrectionBlocked;

    private string? BatchUnavailable( ReviewBatchScope scope ) =>
        current() is { Active: true } ? queue().Unavailable( scope, text ) : text( "NoChangesMatchTheCurrentFilters" );
}
