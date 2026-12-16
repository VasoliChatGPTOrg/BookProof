using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Preparation.Tests;

/// <summary>
/// The checks of the preparation domain, moved with it from the Core suite when the domain left Core (#649, owner direction
/// of 2026-12-15: a module owns the existing tests of its domain). Each check keeps the provenance it carried.
/// </summary>
internal sealed partial class PreparationSuite : BookFixtureSuite
{
    // #585 and #598. Both formats exercise the real writer in a fresh directory, including refused writes.
    private static async Task WithExportDirectoryAsync( string prefix, Func<string, Task> check )
    {
        var directory = Directory.CreateTempSubdirectory( prefix );
        try
        {
            await check( directory.FullName );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    internal async Task<int> RunAsync()
    {
        await TextNormalizationChecks();
        await StructureDetectionChecks();
        await AutomationChecks();
        await TransformRuleChecks();
        await CssTransformChecks();
        await HtmlTransformChecks();
        await HtmlMoveChecks();
        await OcrHeuristicChecks();
        await OcrHeuristicReviewChecks();
        await StructureReviewChecks();
        return Complete();
    }
}
