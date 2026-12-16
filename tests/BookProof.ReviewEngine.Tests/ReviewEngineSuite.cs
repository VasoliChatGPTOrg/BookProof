using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.ReviewEngine.Tests;

internal sealed partial class ReviewEngineSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await ValidationStateChecks();
        await SemanticAnalysis();
        return Complete();
    }
}
