using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings;

/// <summary>Manual checks and workspace refreshes compete for the same comparison and validation result.</summary>
public sealed class ValidationWorkflow(
    FindingsRegistry registry,
    ReviewAnalysis analysis,
    LatestOperation operations,
    Func<EditingSession?> current )
{
    public Task ValidateAsync( Func<Action, IDisposable> progress, Action render, Func<Task> focus ) =>
        RunAsync( progress, render, focus );

    public Task RefreshAsync( Func<Action, IDisposable> progress, Func<Task> rebuild ) =>
        RunAsync( progress, null, rebuild );

    private Task RunAsync( Func<Action, IDisposable> progress, Action? render, Func<Task> present )
    {
        var force = render is not null;
        if ( current() is not { } session )
            return Task.CompletedTask;

        // Canceling the previous operation or starting progress can synchronously replace the book.
        var input = FindingsInput.Of( session );
        return operations.RunAsync( async work =>
        {
            if ( !Current() )
                return;
            using var report = progress( work.Dispose );
            if ( !Current() || !await registry.PrepareValidationAsync( analysis, session, force, work.Token ) || !Current() )
                return;
            if ( render is null )
            {
                analysis.ReconcileReviewDecisions( session );
            }
            else
            {
                render();
            }
            if ( Current() )
            {
                await present();
            }
            return;

            bool Current() => work.IsCurrent && ReferenceEquals( current(), session ) && input.IsCurrent( FindingSource.Validation );
        } );
    }
}
