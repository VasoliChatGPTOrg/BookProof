using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.BlockEditing.Tests;

internal sealed partial class BlockEditingSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await AttributeEditing();
        await TagEditing();

        await ListEditing();
        await DesignBreaks();
        await TargetsAndBreaks();
        return Complete();
    }
}
