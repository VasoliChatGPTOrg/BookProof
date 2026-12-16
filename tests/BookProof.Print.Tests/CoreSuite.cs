using Vipl.BookProof.PrintModel.TestFixtures;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite : PrintFixtureSuite
{
    internal async Task<int> Run()
    {
        await PrintLayoutChecks();
        await PrintStyleChecks();
        await ImageDescriptionChecks();
        await PrintPreparationChecks();
        await PrintParagraphChecks();
        await PrintLineHeightChecks();
        await PrintBreakChecks();
        await PrintColumnChecks();
        await PrintFontChecks();
        await PrintFontRightsChecks();
        await PrintMatterChecks();
        await PrintCoverChecks();
        await PrintNoteChecks();
        await PrintContentsChecks();
        await PrintIndexChecks();
        await PrintPdfChecks();
        await PrintPdfDiagnosticsChecks();
        await PrintRunningChecks();
        await PrintPageMapChecks();
        await PrintSheetChecks();
        await PrintImpositionChecks();
        await PrintSettingMappingChecks();

        return Complete();
    }
}
