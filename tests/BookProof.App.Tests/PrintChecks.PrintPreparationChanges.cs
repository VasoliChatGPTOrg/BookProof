using System.Text;
using PeachDrawing.PDF;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #427 ("before/after inspection", "exact source/changed output anchors", acceptance "before/after diff, source anchors,
    // nondestructive defaults"; approved V17, Preparation › Review, "Compare changes") in the application: the ribbon command lists
    // what preparing the current print changed in the book below the pages of its preview. A selected change shows the page its
    // text is printed on, Enter opens the block it was read from in the Revision, and the export writes the same print while
    // the changes are listed. The command states whether the list is shown, and hides it again. The book keeps its bytes.
    [ AvaloniaFact( DisplayName = "Compare changes lists what preparing the print changed below its pages, and a change leads to its page in the print and its block in the book" ) ]
    public void ComparesPreparationChanges()
    {
        var studio = OpenPreparedPrint();
        var revision = Snapshot( studio.Session.Project.After! );
        var ( preview, table ) = ( studio.PrintPreview, studio.PrintPreview.Changes );
        var print = preview.Artifacts!;
        ClickCommandButton( studio, "print-compare-changes", StudioRibbonTab.Preparation );
        SettlePrintPreview( studio );
        Assert.True( PrintCommandChecked( studio, "print-compare-changes" ) && table.Message is null && preview.Artifacts == print
            && preview.ChangesHeading == UiText.Format( ControlsText.TwoPartDetail, PrintSetupText.PrintChangesTitle, print.PreparationChanges.Length )
            && table.List.Items.OfType<PrintPreparationChange>().Select( change => change.Kind ).Distinct().Order().SequenceEqual( Enum.GetValues<PrintPreparationChangeKind>() ),
            "The changes of the print are not listed below its pages: " + preview.ChangesHeading + " / " + table.Message );
        Assert.True( preview.ShownUnits.All( unit => unit.Bounds.Height <= preview.ViewportSize.Height ),
            $"The list leaves no room for the page: {preview.ShownUnits[ 0 ].Bounds.Size} in {preview.ViewportSize}" );

        // The last quotation stands behind several pages of the second chapter.
        var quoted = print.PreparationChanges.Last( change => change.Kind == PrintPreparationChangeKind.Text );
        table.Select( quoted );
        SettlePrintPreview( studio );
        var pages = PdfPageSource.Open( [ .. print.PagesPdf ] );
        Assert.True( preview.View.Page > 3 && pages.GetText( preview.View.Page ).Text.Contains( "“the last of them”", StringComparison.Ordinal ), "The change did not lead to the page of its text: " + preview.View.Page );
        SaveCapture( studio, "print-preparation-changes.png" );

        table.List.ContainerFromIndex( table.List.SelectedIndex )!.Focus();
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        SettlePrintPreview( studio );
        var source = Encoding.UTF8.GetString( revision[ "second.xhtml" ] );
        Assert.True( studio.State is { ActiveSide: BookSide.Revision, ActivePath: "second.xhtml" }
            && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.SourceOffset == source.IndexOf( "<p>They called it \"the last of them\"", StringComparison.Ordinal )
            && preview.View.Page > 3 && table.List.SelectedItem is PrintPreparationChange shown && shown == quoted,
            "Enter on a change did not open its block in the Revision: " + studio.State.ActivePath + " / " + studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position );

        var pdf = Path.Combine( TempDirectory, "print-prepared.pdf" );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        Assert.True( File.ReadAllBytes( pdf ).SequenceEqual( print.PagesPdf ), "Listing the changes changed what the export writes" );
        ClickCommandButton( studio, "print-compare-changes", StudioRibbonTab.Preparation );
        Assert.True( preview.ChangesHeading is null && !PrintCommandChecked( studio, "print-compare-changes" ), "The command did not hide the list of changes" );
        Assert.True( BookUntouched( studio, revision ), "Listing the changes of the print changed the book" );
        studio.CloseTestSession();
    }

    // Issue #427 (approved V17, dialog "Conversion changes": "Original EPUB remains unchanged", "Compare in workspace"): the
    // dialog of the current print is reached from any workspace. Going on beside the pages opens the Print workspace with the
    // same print, which is not laid out a second time ("the identical prepared artifact"), and the selected change in the list.
    [ AvaloniaFact( DisplayName = "Inspect changes opens from the Edit workspace, and going on beside the pages shows the same print with the selected change" ) ]
    public void InspectsPreparationChanges()
    {
        var studio = OpenPreparedPrint();
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-edit" );
        StatePrint( studio, ( "paper", PrintSettingValue.Of( "A6" ) ) );
        PrintArtifacts? inspected = null;
        studio.DialogAnswers.PrintChanges = print =>
        {
            inspected = print;
            using var dialog = new DialogViewWindow( new PrintChangesDialog( print ) );
            dialog.Show( studio );
            dialog.UpdateLayout();
            Assert.True( dialog.GetVisualDescendants().OfType<ListBoxItem>().Any() && dialog.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == UiText.Format( PrintSetupText.PrintChangesSummary, print.PreparationChanges.Length ) ),
                "The dialog does not list the changes with their count" );
            SaveCapture( dialog, "print-changes-dialog.png" );
            dialog.Close();
            return Task.FromResult<PrintChangesChoice?>( new( print.PreparationChanges[ 1 ] ) );
        };
        Execute( studio, "print-inspect-changes" );
        SettlePrintPreview( studio );
        Assert.True( inspected is not null && studio.State.ActiveWorkspace == WorkspaceKind.Print && studio.PrintPreview is { Stale: false, ChangesHeading: not null } preview && preview.Artifacts == inspected
            && preview.Changes.Selected == inspected.PreparationChanges[ 1 ] && preview.View.Page == inspected.PageFor( inspected.PreparationChanges[ 1 ].Place ),
            "Going on beside the pages did not show the inspected print at the selected change: " + studio.GlobalStatus.Text );
        Assert.True( BookUntouched( studio, revision ), "Inspecting the changes of the print changed the book" );
        studio.CloseTestSession();
    }

    // Issue #427 (acceptance "native layouts at desktop/tablet widths"; native visual evidence): the list below the pages in every
    // theme and capture width, and the dialog in every theme, rendered for review.
    internal void CapturePrintChanges( GuiCaptureReport report )
    {
        var studio = OpenPreparedPrint();
        Execute( studio, "print-compare-changes" );
        SelectRibbonPage( studio, StudioRibbonTab.Preparation );
        studio.PrintPreview.Changes.Select( studio.PrintPreview.Artifacts!.PreparationChanges[ 1 ] );
        CapturePanelAtWidths( report, studio, "print-preparation-changes", () =>
        {
            SettlePrintPreview( studio );
            Assert.True( studio.PrintPreview.ChangesHeading is not null, "The capture of the preparation changes does not list them" );
        } );
        ResizeStudio( studio, 1440 );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            using var dialog = new DialogViewWindow( new PrintChangesDialog( studio.PrintPreview.Artifacts! ) );
            dialog.Show( studio );
            dialog.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            report.Add( dialog, "print-changes-dialog-" + theme, "popup-or-dialog", theme );
            dialog.Close();
        }

        studio.CloseTestSession();
    }

    /// <summary>
    /// The Print workspace, 1440 wide, over a revision whose print is prepared by typographic quotes, the heuristics and a rule of
    /// each kind: reworded, joined, left out, renamed and restyled blocks in two chapters of several pages.
    /// </summary>
    private StudioWindow OpenPreparedPrint()
    {
        var filler = string.Concat( Enumerable.Range( 1, 24 ).Select( index => $"<p>Paragraph {index}: the quick brown fox jumps over the lazy dog and returns to the start of the line.</p>" ) );
        var studio = OpenRevision( TwoChapterBook(
            "<h1>The harbor</h1><p>\"Is it far?\" asked the boy, looking at the sea...</p><p>The harbor lay behind the last row of houses, and the road to it was</p><p>longer than it had seemed from the window of the train.</p>"
            + "<p class='letter'>Dear sister, the colour of the water here changes every hour.</p><p>She answered at once.</p><p>* * *</p><p>Then the winter came.</p>"
            + "<p>&#160;</p><p>&#160;</p>" + filler,
            "<h1>The lighthouse</h1><p>A <i>very</i> old lamp stood in the window.</p>" + filler + "<p>They called it \"the last of them\", and nobody asked why.</p>" ) );
        ResizeStudio( studio, 1440 );
        studio.ChangePrintProfile( PrintProfiles.WithRules( studio.PrintSettings.Profile,
            [ new( PrintRuleKind.Text, true, "colour", "color" ), new( PrintRuleKind.Html, true, "p.letter", "blockquote" ), new( PrintRuleKind.Css, true, "i", "font-weight: bold" ) ] ),
            "test" );
        // A CSS rule writes style attributes, which a print keeps only where its profile keeps the book's own.
        StatePrint( studio,
            ( "punctuation", PrintSettingValue.Of( "smart-punctuation" ) ),
            ( "heuristics", PrintSettingValue.Of( true ) ),
            ( "sceneReplacement", PrintSettingValue.Of( "⁂" ) ),
            ( PrintStylePolicy.KeepInlineKey, PrintSettingValue.Of( true ) ) );
        Execute( studio, "workspace-print" );
        SettlePrintPreview( studio );
        return studio;
    }
}
