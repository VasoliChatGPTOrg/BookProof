using Vipl.BookProof.PrintModel.TestFixtures;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>
/// The checks of the print model, moved with it from the Core suite when the model left Core (#649, owner direction of
/// 2026-12-15: a module owns the existing tests of its domain). Each check keeps the provenance it carried.
/// </summary>
internal sealed partial class PrintModelSuite : PrintFixtureSuite
{
    /// <summary>
    /// Restores a workspace state the way the reader of a project does since the print model left Core (#649): Core restores
    /// the state and carries the profile as text, then the profile's owner rereads it. The checks of #444 that restore a
    /// state use it with their original assertions.
    /// </summary>
    private static WorkspaceState RestoreWorkspace( WorkspaceState? saved, Book? before, Book? after, bool hasPdf )
    {
        var state = WorkspaceState.Restore( saved, before, after, hasPdf );
        PrintProfileFile.RestoreSaved( state );
        return state;
    }

    internal async Task<int> RunAsync()
    {
        await PrintProfileChecks();
        await PrintPrecedenceChecks();
        await PrintInspectorChecks();
        await PrintPreviewChecks();
        await PrintComparisonChecks();
        await PrintRibbonChecks();
        await PaperCatalogChecks();
        await PaperSourceChecks();
        return Complete();
    }
}
