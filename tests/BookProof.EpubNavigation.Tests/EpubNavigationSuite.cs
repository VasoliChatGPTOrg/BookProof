using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.EpubNavigation.Tests;

internal sealed partial class EpubNavigationSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await PageListChecks();
        await TableOfContentsEditing();
        await NotesOfABook();
        await FileOperations();
        await StyleUsageChecks();
        await RelocationChecks();
        return Complete();
    }
}
