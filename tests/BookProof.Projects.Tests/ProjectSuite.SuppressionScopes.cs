using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    [ Fact( DisplayName = "A suppression scope stays suppressed until its outermost scope ends and ignores a repeated end" ) ]
    public void SuppressionScope()
    {
        var restoring = new SuppressionScope();
        Assert.False( restoring.Suppressed, "A new scope started suppressed" );
        var outer = restoring.Enter();
        using ( restoring.Enter() )
        {
            Assert.True( restoring.Suppressed, "The nested scope was not suppressed" );
        }

        Assert.True( restoring.Suppressed, "Ending the nested scope ended the outer one" );
        var nested = restoring.Enter();
        nested.Dispose();
        nested.Dispose();
        Assert.True( restoring.Suppressed, "Ending one scope twice ended the outer one" );
        outer.Dispose();
        Assert.False( restoring.Suppressed, "The outermost scope did not end the suppression" );
    }
}
