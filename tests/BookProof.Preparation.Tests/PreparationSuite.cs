using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Preparation.Tests;

/// <summary>
/// The checks of the preparation domain, moved with it from the Core suite when the domain left Core (#649, owner direction
/// of 2026-12-15: a module owns the existing tests of its domain). Each check keeps the provenance it carried.
/// </summary>
internal sealed partial class PreparationSuite : BookFixtureSuite
{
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
