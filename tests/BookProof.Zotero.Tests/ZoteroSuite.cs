using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Zotero.Tests;

/// <summary>Exercises both providers against scripted transports, including persisted records and credential isolation (#659, #385).</summary>
internal sealed partial class ZoteroSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await ReferenceProviderChecks();
        await ZoteroWebProviderChecks();
        await ConnectionChecks();
        return Complete();
    }
}
