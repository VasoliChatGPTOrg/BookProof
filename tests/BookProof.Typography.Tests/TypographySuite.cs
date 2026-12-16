using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Typography.Tests;

internal sealed partial class TypographySuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await TextTransforms();
        await TypographyEditing();
        return Complete();
    }
}
