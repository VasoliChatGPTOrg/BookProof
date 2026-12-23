using System.Diagnostics;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The print as work that can be stopped (#417, "incremental/cancellable rendering").
public sealed partial class CoreSuite
{
    // Issue #417 ("deterministic incremental/cancellable rendering"): the check of #522 cancels before the work begins.
    // Here the token is canceled while the engine is at work, at a step it announces itself, so no clock decides the
    // outcome: the print ends as canceled and never as a part of a layout, and the same snapshot prints as before.
    [ Theory( DisplayName = "A print canceled while the engine reads styles or lays out pages ends as canceled, and the same snapshot still prints the same" ) ]
    [ InlineData( "document.load" ) ]
    [ InlineData( "css.cascade" ) ]
    [ InlineData( "layout" ) ]
    [ InlineData( "layout.finish" ) ]
    public async Task CancelledAtWork( string step )
    {
        var ( _, _, snapshot ) = await PrintSampleAsync();
        var whole = await BookPrintService.RenderAsync( snapshot, A6Profile(), cancellationToken: TestContext.Current.CancellationToken );
        using var canceled = new CancellationTokenSource();
        using var print = new Activity( nameof( CancelledAtWork ) ).SetIdFormat( ActivityIdFormat.W3C ).Start();
        var reached = 0;
        using ( var listener = new ActivityListener() )
        {
            // The engine's steps are activities. Other checks run at the same time, so only those of this print count.
            listener.ShouldListenTo = source => source.Name == "PeachBrackets";
            listener.Sample = ( ref ActivityCreationOptions<ActivityContext> _ ) => ActivitySamplingResult.PropagationData;
            listener.ActivityStarted = started =>
            {
                if ( started.OperationName == step && started.TraceId == print.TraceId )
                {
                    reached ++;
                    canceled.Cancel();
                }
            };
            ActivitySource.AddActivityListener( listener );
            await Assert.ThrowsAnyAsync<OperationCanceledException>( () => BookPrintService.RenderAsync( snapshot, A6Profile(), canceled.Token ) );
        }

        Assert.True( reached > 0, "The print ended before the engine came to " + step );
        var again = await BookPrintService.RenderAsync( snapshot, A6Profile(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( again.Pdf.AsSpan().SequenceEqual( whole.Pdf.AsSpan() ), "The canceled print changed what the snapshot prints" );
    }
}
