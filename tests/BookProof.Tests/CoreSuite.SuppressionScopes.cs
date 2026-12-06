namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task SuppressionScopeChecks()
    {
        await Test( "A suppression scope stays suppressed until its outermost scope ends and ignores a repeated end",
            () =>
            {
                var restoring = new SuppressionScope();
                Check( !restoring.Suppressed, "A new scope started suppressed" );
                var outer = restoring.Enter();
                using ( restoring.Enter() )
                {
                    Check( restoring.Suppressed, "The nested scope was not suppressed" );
                }

                Check( restoring.Suppressed, "Ending the nested scope ended the outer one" );
                var nested = restoring.Enter();
                nested.Dispose();
                nested.Dispose();
                Check( restoring.Suppressed, "Ending one scope twice ended the outer one" );
                outer.Dispose();
                Check( !restoring.Suppressed, "The outermost scope did not end the suppression" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
    }
}
