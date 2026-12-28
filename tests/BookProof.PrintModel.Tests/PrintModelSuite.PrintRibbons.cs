using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

public sealed partial class PrintModelSuite
{
    // #709. The V18 Print Output ribbon starts with Preflight, but printing and PDF export still take precedence in narrow windows.
    [ Fact ]
    public void PreflightLeadsWithoutDisplacingOutput()
    {
        var output = PrintRibbons.Of( PrintSettingGroup.Output );
        Assert.Equal( [ PrintRibbonSection.Preflight, PrintRibbonSection.Range, PrintRibbonSection.Sheet, PrintRibbonSection.Preview, PrintRibbonSection.Output ],
            output.Sections.Select( group => group.Section ) );
        Assert.Equal( [ 3, 1, 1, 2, 0 ], output.Sections.Select( group => group.Priority ) );
        var preview = output.Sections.Single( section => section.Section == PrintRibbonSection.Preview );
        Assert.Empty( preview.Large );
        Assert.All( preview.Placements, item => Assert.Equal( PrintRibbonSize.Icon, item.Size ) );
        Assert.Equal( [ "print-view-logical", "print-view-sheet", "print-fit-page" ], preview.Rows[ 0 ].Select( item => item.Command ) );
        Assert.Equal( [ "print-previous-page", "print-next-page", "print-inspector" ], preview.Rows[ 1 ].Select( item => item.Command ) );
    }

    // Issue #442 (five print ribbons built from the canonical typed registry, fixed compact grids, direct access to common
    // settings, advanced settings via the inspector): one ribbon for each PrintSettingGroup, every command placed, every
    // binding a real registry setting of the right kind, and every category of a group reachable from its own ribbon, so
    // that the ribbon cannot drift from the settings the inspector shows or edit a value the profile does not hold.
    [ Fact( DisplayName = "The print ribbons are one per setting group, place every command in a two-row grid and bind each to a registry setting of its kind or to a category of the group" ) ]
    public void MapsSettingGroupsToRibbons()
    {
        var faults = new List<string>();
        Assert.True( PrintRibbons.Layouts.Select( ribbon => ribbon.Group ).SequenceEqual( Enum.GetValues<PrintSettingGroup>() ), "The print ribbons are not one per setting group in group order" );
        Assert.True( PrintRibbons.Commands.Select( command => command.Id ).Distinct( StringComparer.Ordinal ).Count() == PrintRibbons.Commands.Length
            && PrintRibbons.Commands.All( command => command.Id.StartsWith( "print-", StringComparison.Ordinal )
            && command.Issue > 0 ),
            "A print command repeats an ID, leaves the print- prefix or names no issue" );
        var placed = PrintRibbons.Layouts.SelectMany( ribbon => ribbon.Placements ).ToArray();
        faults.AddRange( placed.Select( placement => placement.Command ).Where( id => PrintRibbons.Find( id ) is null ).Select( id => id + " is placed but not a command" ) );
        faults.AddRange( PrintRibbons.Commands.Select( command => command.Id ).Except( placed.Select( placement => placement.Command ) ).Select( id => id + " is not placed" ) );
        foreach ( var ribbon in PrintRibbons.Layouts )
        {
            Assert.Same( ribbon, PrintRibbons.Of( ribbon.Group ) );
            var commands = ribbon.Placements.Select( placement => PrintRibbons.Find( placement.Command ) ).OfType<PrintRibbonBinding>().ToArray();
            faults.AddRange( ribbon.Sections.Where( section => section.Rows.Length is 0 or > PrintRibbons.MaximumRows
                || section.Placements.GroupBy( placement => placement.Command ).Any( same => same.Count() > 1 ) ).Select( section => $"{ribbon.Group}/{section.Section} has no grid, more than two rows or a command twice" ) );
            faults.AddRange( ribbon.Categories.Where( category => commands.All( command => command.SettingCategory != category ) ).Select( category => $"{ribbon.Group} reaches no setting of {category}" ) );
            // A ribbon opens only its own group's categories; V17 also offers the conversion diagnostics in Preparation's review.
            faults.AddRange( commands.Where( command => command.Action == PrintRibbonAction.Open
                && PrintSettingGroups.Of( command.Category!.Value ) != ribbon.Group
                && command.Id != "print-diagnostics" ).Select( command => $"{ribbon.Group} opens {command.Category} of another group with {command.Id}" ) );
        }

        faults.AddRange( PrintRibbons.Commands.Where( command =>
        {
            var setting = command.Setting;
            var sizes = placed.Where( placement => placement.Command == command.Id ).Select( placement => placement.Size ).Distinct().ToArray();
            var bound = command.Action switch
            {
                PrintRibbonAction.Edit => setting is { Kind: PrintSettingKind.Number or PrintSettingKind.Choice } && sizes is [ PrintRibbonSize.Field ],
                PrintRibbonAction.Choose => setting is { Kind: PrintSettingKind.Choice } && setting.Choices.Contains( command.Choice! ),
                PrintRibbonAction.Toggle => setting is { Kind: PrintSettingKind.Toggle },
                PrintRibbonAction.Reveal => setting is not null,
                PrintRibbonAction.Open => command.Category is not null && command.Key is null,
                _ => command.Key is null || setting is not null
            };
            return !bound
                || ( sizes.Contains( PrintRibbonSize.Field )
                && command.Action != PrintRibbonAction.Edit );
        } ).Select( command => command.Id + " is not bound as its action requires" ) );
        Assert.True( faults.Count == 0, string.Join( "; ", faults.Take( 8 ) ) );
        // The output, preview, preflight and change review wait for the engine; settings the V17 ribbon edits in place are fields.
        // Issue #454 (Transform rules Text tab): since the text rule editor exists, Text rules and Add rule open it, while
        // the CSS and HTML rules still wait for their kinds of rule (#455, #456); 5d4d26fc (#442) listed Add rule as waiting.
        Assert.True( new[] { "print-text-rules", "print-add-rule" }.All( id => PrintRibbons.Find( id ) is { Action: PrintRibbonAction.Rules, Issue: 454 } ), "Text rules and Add rule do not open the text transform rule editor" );
        // Issue #455 (Transform rules CSS tab): the CSS rules command opens its rule editor since that kind of rule exists;
        // #454 listed it as waiting until then, and the HTML rules (#456) still wait.
        Assert.True( PrintRibbons.Find( "print-css-rules" ) is { Action: PrintRibbonAction.Rules, Issue: 455 }, "CSS rules does not open the CSS transform rule editor" );
        // Issue #456 (Transform rules HTML tab): the HTML rules command opens its rule editor since that kind of rule
        // exists; #454 and #455 listed it as waiting until then.
        Assert.True( PrintRibbons.Find( "print-html-rules" ) is { Action: PrintRibbonAction.Rules, Issue: 456 }, "HTML rules does not open the HTML transform rule editor" );
        // Issue #451 (explicit apply and Undo) and issue #452 (each rule reports locations and confidence, allow acceptance or
        // rejection): Normalize book text and Heuristic processing open reviewed preparations that start from their category's
        // settings; Heuristic processing opened its inspector category until the review existed (5d4d26fc, #442).
        Assert.True( PrintRibbons.Find( "print-normalize-text" ) is { Action: PrintRibbonAction.Review, Issue: 451, Category: PrintSettingCategory.TextNormalization, Key: null }
            && PrintRibbons.Find( "print-heuristics" ) is { Action: PrintRibbonAction.Review, Issue: 452, Category: PrintSettingCategory.Heuristics, Key: null },
            "Normalize book text or Heuristic processing does not open its review" );
        // Issue #453 (matched-element preview/count; validate invalid XPath): Detect chapters and Page break rules open the
        // structure review, starting from the chapter and break expressions whose status their tooltips keep stating;
        // both revealed their inspector settings until the review existed (5d4d26fc, #442).
        Assert.True( PrintRibbons.Find( "print-detect-chapters" ) is { Action: PrintRibbonAction.Review, Issue: 453, Key: "chapterXpath", SettingCategory: PrintSettingCategory.StructureDetection }
            && PrintRibbons.Find( "print-page-break-rules" ) is { Action: PrintRibbonAction.Review, Issue: 453, Key: "breakXpath", SettingCategory: PrintSettingCategory.StructureDetection },
            "Detect chapters or Page break rules does not open the structure review" );
        // Issue #442 (no fake effects; separate linked issues for missing operations): with the preview, PDF export,
        // preflight and every rule editor built, one command still waits for the part that is really missing, with the open
        // issue that owns it: a printer (#418). 7a2514ab listed the before and after comparison of two prints (#591) as well.
        // Issue #591 ("Implement before/after print comparison"): Before and after compares two prints in the preview
        // since that comparison exists, so it is a preview command owned by #591 and no longer waits.
        // Issue #427 ("before/after inspection"; approved V17, Preparation › Review): a print applies the preparation of its
        // profile (#690) and keeps what that changed in the book, so Compare changes lists it in the preview and Inspect changes
        // in a dialog. #442 had both wait for such a print, owned by #454.
        // Issue #418 ("native print dialog"): Print works since there are printers, so no print command waits for a part of the application
        // and the ribbon has no such state any more.
        Assert.True( PrintRibbons.Find( "print-compare" ) is { Action: PrintRibbonAction.Preview, Preview: PrintPreviewCommand.Compare, Issue: 591, Checkable: true }
            && PrintRibbons.Find( "print-compare-changes" ) is { Action: PrintRibbonAction.Preview, Preview: PrintPreviewCommand.Changes, Issue: 427, Checkable: true }
            && PrintRibbons.Find( "print-inspect-changes" ) is { Action: PrintRibbonAction.Output, Output: PrintOutputCommand.Changes, Issue: 427, Checkable: false },
            "A comparison is not offered" );
        Assert.True(
        // Issues #418 (PDF export) and #461 (preflight and its report): since the print engine is reachable from
        // the workspace, Export PDF, Preflight and Conversion report work on the print and no longer wait;
        // 5d4d26fc (#442) listed them as waiting until then. Print (print-document) joined them with the printers (#418).
        PrintRibbons.Find( "print-export-pdf" ) is { Action: PrintRibbonAction.Output, Output: PrintOutputCommand.ExportPdf, Issue: 418, Key: null }
        && PrintRibbons.Find( "print-preflight" ) is { Action: PrintRibbonAction.Output, Output: PrintOutputCommand.Preflight, Issue: 461 }
        && PrintRibbons.Find( "print-conversion-report" ) is { Action: PrintRibbonAction.Output, Output: PrintOutputCommand.Report, Issue: 461 }
        && PrintRibbons.Find( "print-document" ) is { Action: PrintRibbonAction.Output, Output: PrintOutputCommand.Print, Issue: 418, Key: null }
        && PrintRibbons.Commands.Count( command => command.Output is not null ) == Enum.GetValues<PrintOutputCommand>().Length
        // Issue #446 (print preview controls): since the preview exists, its arrangement, surface, scale, guide and
        // step commands change the view of the preview and no longer wait; 5d4d26fc (#442) listed print-view-single
        // and print-fit-page as waiting until then. Issue #591 (before/after print comparison): Before and after
        // (print-compare) is the one preview command #591 owns; 3f59a5c0 (#446) left it waiting.
        && PrintRibbons.Commands.Where( command => command.Action == PrintRibbonAction.Preview ).Select( command => command.Preview ).Order().SequenceEqual( Enum.GetValues<PrintPreviewCommand>().Cast<PrintPreviewCommand?>() )
        && PrintRibbons.Commands.Where( command => command.Preview is not null ).All( command => command is { Action: PrintRibbonAction.Preview, Key: null }
        && command.Issue == command.Preview switch
        {
            PrintPreviewCommand.Compare => 591,
            PrintPreviewCommand.Changes => 427,
            _ => 446
        } )
        && PrintRibbons.Find( "print-next-page" ) is { Checkable: false }
        && PrintRibbons.Find( "print-margin-guides" ) is { Checkable: true }
        && PrintRibbons.Commands.Where( command => command.Action == PrintRibbonAction.Edit ).Select( command => command.Key ).Order( StringComparer.Ordinal ).SequenceEqual( [ "binding",
            "columnGap",
            "columns",
            "copies",
            "coverMode",
            "duplex",
            "font",
            "footer",
            "gutter",
            "header",
            "imposition",
            "indent",
            "leading",
            "orientation",
            "pdfFormat",
            "punctuation",
            "range",
            "sheetOrientation",
            "size",
            "spaceAfter",
            "spaceBefore",
            "tocPlacement",
            "transliterate" ],
            StringComparer.Ordinal ),
            "An output or preview command is missing, or the ribbon fields are not the V17 direct settings" );
    }
}
