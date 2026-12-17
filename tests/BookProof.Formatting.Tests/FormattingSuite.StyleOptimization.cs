using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #677. A dialog for one file cannot approve an optimization after the user changes tabs.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task ChangingDocumentRetiresStyleApproval( bool duringOptions )
    {
        var library = await LibraryAsync();
        var host = library.Host;
        host.ActiveRevisionPath = LibraryChapter;
        var version = library.Session.ChangeVersion;
        var previews = 0;
        StyleOptimizationWorkflow workflow = new( host,
            ( _, _ ) =>
            {
                if ( duringOptions )
                {
                    host.ActiveRevisionPath = null;
                }
                return Task.FromResult<StyleOptimizationSettings?>( new( StyleOptimizationScope.CurrentHtml, StyleOptimizationMode.Conservative ) );
            },
            _ =>
            {
                previews ++;
                host.ActiveRevisionPath = null;
                return Task.FromResult<StyleOptimizationChoice?>( new() );
            },
            () => new CancellationTokenSource(),
            () => throw new InvalidOperationException() );
        await workflow.RunAsync( null, () => false );
        Assert.Equal( duringOptions ? 0 : 1, previews );
        Assert.Equal( version, library.Session.ChangeVersion );
        Assert.Equal( FormattingText.BookStyleTargetChanged, library.LastReport );
        Assert.Equal( 0, host.Refreshes );
    }
}
