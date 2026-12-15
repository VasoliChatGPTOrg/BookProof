using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #588 ("columns/columnGap engine mapping"; "preview/PDF identity"; GUI checks and native controls per #399): the
    // columns and column gap fields of the Print ribbon state applied settings now, so their tooltips and the status after
    // an edit say nothing of a waiting issue. The preview then shows the print of the revision in two columns: the PDF it
    // shows is, byte for byte, what the engine writes for the revision with the same profile, and that layout has two
    // columns where the earlier print had one. Undo takes both fields back; only the project's profile changes.
    private void PrintColumnSettings() => Test( "The print columns and column gap ribbon fields store applied settings, and the preview shows the engine's PDF of the revision in those columns",
        () =>
    {
        var studio = OpenPrintBook( 30 );
        var ( panel, preview, revision ) = ( studio.PrintSettings, studio.PrintPreview, Snapshot( studio.Session.Project.After! ) );
        Execute( studio, "workspace-print" );
        Pump( () => studio.PrintPreviewTask );
        var single = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );
        foreach ( var ( id, key ) in new[] { ( "print-columns", "columns" ), ( "print-column-gap", "columnGap" ) } )
        {
            var definition = PrintSettingRegistry.Find( key )!;
            Check( definition is { NotAppliedIssue: null, Printed: true } && PrintSettingText.Effect( definition ) is null
                   && ToolTip.GetTip( PrintColumnField( studio, id ) ) is string tip && !tip.Contains( UiText.Format( PrintSetupText.PrintSettingStateNotApplied, 588 ), StringComparison.Ordinal ),
                $"The {key} field still says that the print does not apply it" );
        }

        SetPrintColumnExample( studio );
        var gap = PrintSettingRegistry.Find( "columnGap" )!;
        Check( PrintProfiles.Value( panel.Profile, "columns" ).Number == 2m && PrintProfiles.Value( panel.Profile, "columnGap" ).Number == 8m
               && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintSettingStored, PrintSettingText.Label( gap ), PrintSettingText.Value( gap, PrintSettingValue.Of( 8m ) ) ),
            "The ribbon fields did not store the columns as applied settings: " + studio.GlobalStatus.Text );

        Pump( () => studio.PrintPreviewTask );
        var columns = preview.Artifacts!;
        var rendering = BookPrintService.RenderAsync( BookSnapshot.Capture( studio.Session.Project.After! ), panel.Profile );
        Pump( rendering );
        var direct = rendering.Result;
        Check( !preview.Stale && columns != single && columns.PagesPdf.SequenceEqual( direct.Pdf ) && columns.PageCount == direct.Layout.PageCount && columns.Findings.IsEmpty,
            "The preview does not show the engine's PDF of the revision in columns" );
        Check( Columns( direct.Layout.Pages[ 0 ] ) == 2 && direct.Layout.Pages.Take( direct.Layout.PageCount - 1 ).All( page => Columns( page ) == 2 )
               && single.PageTexts[ 0 ] != columns.PageTexts[ 0 ],
            "The print of the revision is not in two columns: " + Columns( direct.Layout.Pages[ 0 ] ) );

        Check( panel.UndoChange() && panel.UndoChange() && panel.Profile.Values.IsEmpty, "Undo did not take back the column gap and then the columns" );
        Check( BookUntouched( studio, revision ), "Printing in columns changed the revision" );
        studio.CloseTestSession();
        return;

        // A full page in columns starts its lines at as many left edges as it has columns.
        static int Columns( PrintPage page ) => page.TextRuns.Select( run => Math.Round( run.Bounds.Left ) ).Distinct().Count();
    } );

    // Issue #588 ("language without patterns diagnostic if possible"; "clear exceptions/warnings" of #449; GUI checks per
    // #399): with the Print ribbon's hyphenation toggle on, a revision with a Hungarian paragraph, a language the engine has
    // no hyphenation patterns for, shows the finding in the preview's problem line, whose tooltip lists the print's findings; switched off again, the
    // print reports nothing. Only the project's profile changes, never the revision.
    private void PrintHyphenationPatternFinding() => Test( "The print hyphenation toggle reports in the preview a language of the revision that has no hyphenation patterns, and nothing once it is off",
        () =>
    {
        const string hungarian = "Az önkormányzatok egészségügyi intézményei magyarországi kormányzati támogatással működnek.";
        var studio = OpenRevision( TwoChapterBook( $"<p>The first chapter.</p><p lang='hu' xml:lang='hu'>{hungarian}</p>", "<p>The second chapter.</p>" ) );
        ResizeStudio( studio, 1440 );
        var revision = Snapshot( studio.Session.Project.After! );
        var preview = studio.PrintPreview;
        Execute( studio, "workspace-print" );
        Pump( () => studio.PrintPreviewTask );
        Check( preview.Artifacts is { Findings.IsEmpty: true }, "The print without hyphenation reported a finding" );

        Execute( studio, "print-hyphenation" );
        Pump( () => studio.PrintPreviewTask );
        var finding = ErrorText.Format( PrintText.PrintHyphenationPatternsMissing, "hu" );
        Check( PrintProfiles.Value( studio.PrintSettings.Profile, "hyphenation" ).Flag && preview.Artifacts is { Findings: [ var reported ] } && reported == finding
               && preview.ProblemText.Contains( UiText.Format( PrintSetupText.PrintPreviewFindings, 1 ), StringComparison.Ordinal ),
            "The preview does not report the language without hyphenation patterns: " + preview.ProblemText );

        Execute( studio, "print-hyphenation" );
        Pump( () => studio.PrintPreviewTask );
        Check( preview.Artifacts is { Findings.IsEmpty: true } && BookUntouched( studio, revision ), "Switching hyphenation off kept the finding, or the print changed the revision" );
        studio.CloseTestSession();
    } );

    // Issues #588 and #399 (native visual evidence): capture the actual paginated preview with two columns
    // and the chosen gap, after both the current print and the first page bitmap are ready.
    private void CapturePrintColumns() => Test( "The print preview renders two typeset columns in each application theme and width",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Print column captures need a capture report." );
        var studio = OpenPrintBook( 30 );
        StatePrint( studio, ( "sheetPaper", PrintSettingValue.Of( "A3" ) ) );
        Execute( studio, "workspace-print", "print-view-single", "print-fit-page" );
        SelectRibbonPage( studio, StudioRibbonTab.PageLayout );
        SetPrintColumnExample( studio );

        CapturePanelAtWidths( report,
            studio,
            "print-columns",
            () =>
        {
            SettlePrintPreview( studio );
            var preview = studio.PrintPreview;
            Check( !preview.Stale && preview.Artifacts is { PageCount: > 1, Findings.IsEmpty: true, SheetsPdf.IsEmpty: false }
                && preview.ShownUnits is [ { Unit: 0, Image: not null } ]
                && PrintProfiles.Value( studio.PrintSettings.Profile, "columns" ).Number == 2m
                && PrintProfiles.Value( studio.PrintSettings.Profile, "columnGap" ).Number == 8m,
                "The capture did not show the first page of the current two-column print" );
        } );
        studio.CloseTestSession();
    } );

    private static void SetPrintColumnExample( StudioWindow studio )
    {
        PrintColumnField( studio, "print-columns" ).Value = 2m;
        Dispatcher.UIThread.RunJobs();
        PrintColumnField( studio, "print-column-gap" ).Value = 8m;
        Dispatcher.UIThread.RunJobs();
    }

    private static NumericUpDown PrintColumnField( StudioWindow studio, string id ) => studio.Commands[ id ].OfType<NumericUpDown>().Single();
}
