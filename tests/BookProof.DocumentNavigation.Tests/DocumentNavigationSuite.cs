using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.DocumentNavigation.Tests;

internal sealed partial class DocumentNavigationSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await Outline();
        await Locations();
        await Search();
        return Complete();
    }
}
