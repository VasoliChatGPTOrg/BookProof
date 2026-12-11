using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite : BookFixtureSuite
{
    internal async Task<int> Run()
    {
        await SerbianCatalogChecks();

        return Complete();
    }
}
