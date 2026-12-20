using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

public sealed partial class FindingsSuite
{
    // #681. A manual check forces a fresh report. Rebuilding the same workspace reuses its published rows.
    [ Fact ]
    public async Task ValidationAndRefreshShareResults()
    {
        var session = await RegistrySession();
        using var analysis = new ReviewAnalysis( _ => [] );
        using var operations = new LatestOperation();
        var progress = new SuppressionScope();
        var registry = new FindingsRegistry();
        ValidationWorkflow checks = new( registry, analysis, operations, () => session );
        var events = new List<string>();
        await checks.ValidateAsync( Progress, () => events.Add( "render" ), () => Record( "focus" ) );
        var first = registry.Current( session, FindingSource.Validation );
        Assert.NotNull( first );
        await checks.RefreshAsync( Progress, () => Record( "rebuild" ) );
        Assert.Same( first, registry.Current( session, FindingSource.Validation ) );
        Assert.Equal( 1, analysis.ValidationRuns );

        await checks.ValidateAsync( Progress, () =>
        {
            events.Add( "render" );
            operations.Cancel();
        }, () => Record( "unexpected focus" ) );
        Assert.Equal( 2, analysis.ValidationRuns );
        Assert.Equal( [ "render", "focus", "rebuild", "render" ], events );
        Assert.False( operations.IsRunning );
        Assert.False( progress.Suppressed );
        return;

        Task Record( string name )
        {
            events.Add( name );
            return Task.CompletedTask;
        }

        IDisposable Progress( Action _ ) => progress.Enter();
    }

    // #681. Progress may synchronously cancel a check or open another session before the worker starts.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task RejectsInvalidatedValidationStart( bool cancelRequest )
    {
        var session = await RegistrySession();
        var other = await RegistrySession();
        using var operations = new LatestOperation();
        var progress = new SuppressionScope();
        using var analysis = new ReviewAnalysis();
        ValidationWorkflow checks = new( new(), analysis, operations, () => session );
        await checks.RefreshAsync( cancel =>
        {
            if ( cancelRequest )
            {
                cancel();
            }
            else
            {
                session = other;
            }
            return progress.Enter();
        }, () => throw new InvalidOperationException() );
        Assert.Equal( 0, analysis.ValidationRuns );
        Assert.False( operations.IsRunning );
        Assert.False( progress.Suppressed );
    }
}
