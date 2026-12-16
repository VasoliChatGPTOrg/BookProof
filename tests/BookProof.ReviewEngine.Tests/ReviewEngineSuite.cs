using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.ReviewEngine.Tests;

internal sealed partial class ReviewEngineSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await CultureIndependenceChecks();

        await ValidationStateChecks();
        await SemanticAnalysis();
        await ReportChecks();
        return Complete();
    }
}
