using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // Moved from the Core suite (CoreSuite.PrintInspector.cs) with the engine mappings it reads (#658, owner direction of
    // 2026-12-15 under #644): the check compares the registry's marks with the settings the engine applies, so it needs both
    // packages. Its assertions are unchanged.
    // Issue #443 (engine-not-applied status; no fake effect): a field the print does not apply must say so and name the
    // issue that builds it, and a field it applies must not. The registry's marks are checked against the keys the
    // existing engine mappings read, less those they read only to report as not applied, so a mark cannot drift from
    // what a print does when a mapping gains or loses a setting. Issue #595 (printIndex applied, no fake effect): the
    // printed index reads printIndex, so the setting is applied and its notice is gone.
    // Issue #593 (coverFile, coverAspect, preferSourceCover, sort and rating fields), changing this check of 7a2514ab:
    // the front matter applies every cover setting it reads, so it no longer lists keys read only to report them.
    // Issue #588 (columns/columnGap engine mapping): the column style reads columns and columnGap, so both are applied
    // and their notices are gone.
    // Issue #690 (output-copy pipeline, transferred from #451/#452): PrintPreparation applies punctuation, transliterate and
    // every heuristic setting to the output copy, so their notices are gone; encoding then still waited for #451. Issue #690
    // (transferred #453 structure items): PrintOutputStructure and PrintOutputAlternateText apply chapterMark, breakXpath,
    // removeFirstImage and altFromMetadata, and PrintOutputFakeMargins fakeMargins, to the output copy; startXpath waited for
    // #453 until #690 applied it too (PrintOutputStructure marks the reading start, the PDF opens there), so its check now
    // expects it applied. PrintInputEncoding applies the encoding override (#451) to the output copy.
    // Issue #418 ("print ranges"): an output writes the pages PrintOutputRange reads from range and rangeCustom, so both are
    // applied and their notices are gone. Issue #418 ("copies"): a job on a printer has as many copies as PrintJobDefaults reads, and with it
    // the last setting that waited for its issue is applied. The registry has no mark for a waiting setting any more, so a setting that no
    // mapping reads fails here unless it changes only the interface.
    [ Fact( DisplayName = "Every print setting is applied by an engine mapping or says that it changes only the interface" ) ]
    public void SettingCoverage()
    {
        ImmutableArray<string>[] mappings = [ PrintMargins.SettingKeys,
            PrintPreparation.SettingKeys,
            PrintOutputStructure.SettingKeys,
            [ PrintOutputAlternateText.SettingKey ],
            [ PrintOutputFakeMargins.SettingKey ],
            [ PrintInputEncoding.SettingKey ],
            PrintPageSizes.SettingKeys,
            PrintStylePolicy.SettingKeys,
            [ PrintExtraCss.SettingKey ],
            PrintFontStyle.SettingKeys,
            PrintParagraphStyle.SettingKeys,
            PrintBreakStyle.SettingKeys,
            PrintColumnStyle.SettingKeys,
            PrintFrontMatter.SettingKeys,
            PrintOutputMetadata.SettingKeys,
            PrintContentsSettings.SettingKeys,
            PrintIndex.SettingKeys,
            PrintNoteSettings.SettingKeys,
            PrintRunningSettings.SettingKeys,
            PrintPdfSettings.SettingKeys,
            PrintImpositionSettings.SettingKeys,
            PrintOutputRange.SettingKeys,
            PrintJobDefaults.SettingKeys ];
        var applied = mappings.SelectMany( keys => keys ).Except( PrintPdfSettings.UnappliedKeys, StringComparer.Ordinal ).ToHashSet( StringComparer.Ordinal );
        // A toggle that hands an applied setting to the book or the device takes effect through the resolver.
        applied.UnionWith( PrintSettingRegistry.All.Where( definition => applied.Contains( definition.Key ) ).SelectMany( definition => new[] { definition.YieldsToDocumentWhen, definition.YieldsToDeviceWhen } ).OfType<string>() );
        var marked = PrintSettingRegistry.All.Where( definition => definition.Printed ).Select( definition => definition.Key ).ToHashSet( StringComparer.Ordinal );
        Assert.True( marked.SetEquals( applied ), "Marked as applied but read by no mapping: " + string.Join( ", ", marked.Except( applied ) ) + "; applied but marked otherwise: " + string.Join( ", ", applied.Except( marked ) ) );
        Assert.True( PrintSettingRegistry.All.Where( definition => definition.InterfaceOnly ).Select( definition => definition.Key ).SequenceEqual( [ "unit" ] )
            && PrintSettingRegistry.Find( "startXpath" ) is { Printed: true }
            && PrintSettingRegistry.Find( "fakeMargins" ) is { Printed: true }
            && PrintSettingRegistry.Find( "heuristics" ) is { Printed: true }
            && PrintSettingRegistry.Find( "hyphenation" ) is { Printed: true },
            "Another setting than the unit changes only the interface, or one the print applies is not marked so" );
        Assert.True( PrintRibbons.Commands.All( command => command.Setting is not { InterfaceOnly: true } ), "A print ribbon command states a setting that changes only the interface" );
    }
}
