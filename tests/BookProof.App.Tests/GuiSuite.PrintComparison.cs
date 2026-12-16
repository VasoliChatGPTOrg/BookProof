using Avalonia.Automation;
using Vipl.BookProof.App.Print;
using Vipl.BookProof.UI.Themes;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>A book of two chapters of that many paragraphs each, with words of the second chapter's paragraphs from <paramref name="revisedFrom"/> on changed.</summary>
    private Book PrintComparisonBook( int paragraphs, int revisedFrom = int.MaxValue )
    {
        return TwoChapterBook( Chapter( "First", int.MaxValue ), Chapter( "Second", revisedFrom ) );

        string Chapter( string name, int revised ) => string.Concat( Enumerable.Range( 1, paragraphs ).Select( index =>
            $"<p>{name} {index}: the quick brown fox {( index >= revised ? "leaps far beyond" : "jumps over" )} the lazy dog and returns to the start of the line.</p>" ) );
    }

    private static void SettlePrintComparison( StudioWindow studio )
    {
        Pump( () => studio.PrintPreviewTask );
        studio.UpdateLayout();
        Pump( studio.PrintPreview.ImagesTask );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
    }

    private void PrintComparisonChecks()
    {
        // Issue #591 ("Implement before/after print comparison"; "Verify narrow/long layouts, calibrated scale,
        // cancellation/stale, same artifact as PDF"): Before and after, run from its ribbon control, lays out the Original
        // with the project's profile by the same engine and shows its pages before the pages of the Revision, at one scale
        // and from one place; the export still writes the Revision's print, and neither book changes.
        Test( "Before and after shows the print of the Original beside the print of the Revision at one scale, names the pages that differ and leaves the export and both books unchanged",
            () =>
        {
            // Twenty paragraphs a chapter; the Revision rewords the second chapter from its tenth paragraph and adds ten more,
            // so its print differs from the middle on and runs longer than the Original's.
            var original = PrintComparisonBook( 20 );
            var studio = OpenBooks( original, PrintComparisonBook( 30, revisedFrom: 10 ) );
            ResizeStudio( studio, 1440 );
            var originalBytes = Snapshot( studio.Session.Project.Before! );
            var revisionBytes = Snapshot( studio.Session.Project.After! );
            Execute( studio, "workspace-print" );
            SettlePrintComparison( studio );
            var preview = studio.PrintPreview;
            var print = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );
            Check( studio.CommandUnavailable( "print-compare" ) is null && !PrintCommandChecked( studio, "print-compare" ) && !preview.Comparing && preview.Captions.Count == 0,
                "Before and after is not offered with an Original, or compares before it is asked to" );

            // The real control of the Typography ribbon starts the comparison.
            SelectRibbonPage( studio, StudioRibbonTab.Typesetting );
            studio.Commands[ "print-compare" ].First( control => control.IsEffectivelyVisible ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            SettlePrintComparison( studio );
            var before = preview.Before ?? throw new InvalidOperationException( "Nothing was compared: " + preview.BeforeNote + " " + preview.StatusText );
            Check( preview.Comparing && PrintCommandChecked( studio, "print-compare" ) && before.Basis == PrintComparisonBasis.Original && preview.Artifacts == print
                && preview.Captions.SequenceEqual( [ PrintSetupText.PrintCompareBeforeOriginal, PrintSetupText.PrintCompareAfter ] ),
                "Before and after did not put the print of the Original before the unchanged print of the Revision" );

            // The before print is the engine's print of the Original with the same profile, byte for byte.
            var rendering = PrintEngine.RenderAsync( BookSnapshot.Capture( original ), studio.PrintSettings.Profile, CancellationToken.None );
            Pump( rendering );
            var direct = rendering.Result;
            Check( before.Artifacts.PagesPdf.SequenceEqual( direct.PagesPdf ) && before.Artifacts.PageCount < print.PageCount && before.Profile == studio.PrintSettings.Profile,
                $"The before print is not the print of the Original: {before.Artifacts.PageCount} against {print.PageCount} pages" );

            // One scale and one place: the same page of both prints, as large as each other, both inside the viewport.
            var ( beforeUnit, afterUnit ) = ( preview.ShownBeforeUnits.Single(), preview.ShownUnits.Single() );
            Check( beforeUnit.Unit == 0 && afterUnit.Unit == 0 && beforeUnit.Image is not null && afterUnit.Image is not null && Math.Abs( beforeUnit.Bounds.Width - afterUnit.Bounds.Width ) < 0.5
                && BothFit() && beforeUnit.GuidesShown && beforeUnit.Guides.Length == afterUnit.Guides.Length,
                $"The two prints are not shown at one scale inside the viewport: {beforeUnit.Bounds.Size} and {afterUnit.Bounds.Size} in {preview.ViewportSize}" );
            var changed = before.Pages.ChangedPages;
            Check( changed.Length > 0 && !before.Pages.Differs( 0 ) && preview.StatusText.Contains( UiText.Format( PrintSetupText.PrintCompareDiffers, changed.Length, print.PageCount ), StringComparison.Ordinal )
                && preview.StatusText.Contains( PrintSetupText.PrintCompareShownSame, StringComparison.Ordinal ),
                "The status does not say how many pages differ and that the first page is the same: " + preview.StatusText );
            SaveCapture( studio, "print-compare-single.png" );

            // Stepping moves both prints; on a changed page the status says so.
            while ( preview.View.Page < changed[ 0 ] )
            {
                Execute( studio, "print-next-page" );
            }

            Check( preview.ShownBeforeUnits.Single().Unit == changed[ 0 ] && preview.StatusText.Contains( PrintSetupText.PrintCompareShownDiffer, StringComparison.Ordinal ) && studio.GlobalStatus.Text == preview.StatusText,
                "Stepping did not move both prints to the first changed page: " + preview.StatusText );

            // Facing spreads of both prints.
            Execute( studio, "print-view-facing" );
            SettlePrintComparison( studio );
            Check( preview.ShownBeforeUnits.Select( unit => unit.Unit ).SequenceEqual( preview.ShownUnits.Select( unit => unit.Unit ) ) && preview.ShownUnits.Count == 2 && BothFit(),
                "Facing pages do not show the same spread of both prints, fitted" );
            SaveCapture( studio, "print-compare-facing.png" );
            Execute( studio, "print-view-single" );

            // Long layouts: past the Original's last page the before print has an empty place that says so.
            while ( preview.View.Page < print.PageCount - 1 )
            {
                Execute( studio, "print-next-page" );
            }

            Check( preview.ShownBeforeUnits.Single() is { Image: null, Guides.IsEmpty: true } missing
                && AutomationProperties.GetName( missing ) == UiText.Format( PrintSetupText.PrintCompareBeforeUnit, PrintSetupText.PrintCompareNoUnit )
                && preview.ShownUnits.Single().Unit == print.PageCount - 1 && preview.StatusText.Contains( PrintSetupText.PrintCompareShownDiffer, StringComparison.Ordinal ),
                "A page the Original does not have was not shown as an empty place" );

            // Narrow windows still fit both prints.
            ResizeStudio( studio, 480 );
            studio.UpdateLayout();
            Check( preview.ViewportSize.Width <= 0 || BothFit(), $"A narrow window clips the compared pages: {preview.ShownUnits[ 0 ].Bounds.Size} in {preview.ViewportSize}" );
            ResizeStudio( studio, 1440 );
            studio.UpdateLayout();

            // Calibrated actual size applies to both prints alike.
            studio.Options.Print.DisplayCalibrationPercent = 125;
            Execute( studio, "print-actual-size" );
            studio.UpdateLayout();
            var calibrated = print.PageWidthPoints * PrintPreviewScale.PixelsPerPoint * 1.25;
            Check( Math.Abs( preview.ShownUnits[ 0 ].Bounds.Width - calibrated ) < 1 && Math.Abs( preview.ShownBeforeUnits[ 0 ].Bounds.Width - calibrated ) < 1,
                $"Actual size does not follow the display calibration for both prints: {preview.ShownUnits[ 0 ].Bounds.Width} against {calibrated}" );
            studio.Options.Print.DisplayCalibrationPercent = 100;
            Execute( studio, "print-fit-page" );

            // High zoom: the wheel with Control zooms in steps and both prints are rendered again, sharper; fitting returns to the preview's own resolution.
            while ( preview.View.Page > 0 )
            {
                Execute( studio, "print-previous-page" );
            }

            studio.UpdateLayout();
            var viewport = preview.GetVisualDescendants().OfType<ScrollViewer>().First( scroll => scroll.Classes.Contains( StudioClasses.PrintPreviewViewport ) );
            var middle = viewport.TranslatePoint( new Point( viewport.Bounds.Width / 2, viewport.Bounds.Height / 2 ), studio )!.Value;
            while ( preview.ShownPercent < 300 )
            {
                studio.MouseWheel( middle, new Vector( 0, 1 ), RawInputModifiers.Control );
                studio.UpdateLayout();
            }

            Pump( preview.ImagesTask );
            Dispatcher.UIThread.RunJobs();
            var dpi = preview.StageDpi;
            Check( preview.View.Zoom == PrintPreviewZoom.Custom && dpi > studio.Options.Print.PreviewDpi && dpi <= studio.Options.Print.MaximumZoomDpi
                && Math.Abs( preview.ShownUnits[ 0 ].Image!.PixelSize.Width - print.PageWidthPoints * dpi / 72 ) < 2
                && Math.Abs( preview.ShownBeforeUnits[ 0 ].Image!.PixelSize.Width - before.Artifacts.PageWidthPoints * dpi / 72 ) < 2,
                $"A zoomed page was not rendered again at a sharper resolution: {dpi} dpi, {preview.ShownUnits[ 0 ].Image?.PixelSize} pixels at {preview.ShownPercent} %" );
            Execute( studio, "print-fit-page" );
            Check( preview.StageDpi == studio.Options.Print.PreviewDpi && BothFit(), "Fitting again did not return to the preview's own images" );

            // Stale and cancelled work: of two quick profile changes only the last is shown, with the Original laid out again in it.
            var superseded = SupersedePrint( studio );
            Check( preview.Stale && preview.Before == before, "A changed profile did not mark the compared prints as stale while new ones are made" );
            Pump( superseded );
            SettlePrintComparison( studio );
            Check( !preview.Stale && Math.Abs( preview.Artifacts!.PageWidthPoints - 595.28 ) < 1 && Math.Abs( preview.Before!.Artifacts.PageWidthPoints - 595.28 ) < 1 && preview.Comparing,
                "The compared prints are not both those of the last profile" );

            // The export writes the print of the Revision the preview shows, comparing or not.
            var pdf = Path.Combine( TempDirectory, "print-compare.pdf" );
            Pump( studio.ExportPrintPdfToAsync( pdf ) );
            Check( File.ReadAllBytes( pdf ).SequenceEqual( preview.Artifacts!.PagesPdf ), "Comparing changed what the export writes" );

            // Leaving the workspace stops the work; Before and after again stops comparing.
            var shown = preview.Before;
            StatePrint( studio, ( "paper", PrintSettingValue.Of( "A5" ) ) );
            Execute( studio, "workspace-edit" );
            Pump( () => studio.PrintPreviewTask );
            Check( preview.Before == shown, "Work on the compared prints went on after the workspace was left" );
            Execute( studio, "workspace-print" );
            SettlePrintComparison( studio );
            Execute( studio, "print-compare" );
            studio.UpdateLayout();
            Check( !preview.Comparing && preview.ShownBeforeUnits.Count == 0 && preview.Captions.Count == 0 && !PrintCommandChecked( studio, "print-compare" ) && Math.Abs( preview.Artifacts!.PageWidthPoints - 419.53 ) < 1,
                "Before and after did not stop comparing" );
            Check( Preserved( studio.Session.Project.Before!, originalBytes ) && Preserved( studio.Session.Project.After!, revisionBytes ) && studio.Session.Buffers.All( buffer => !buffer.Modified ) && !studio.Session.CanUndo,
                "Comparing prints changed a book, a draft or the history" );
            studio.CloseTestSession();
            return;

            // Both prints lie whole inside the viewport, side by side.
            bool BothFit() => preview.ShownUnits.Concat( preview.ShownBeforeUnits ).All( unit => unit.Bounds.Height <= preview.ViewportSize.Height )
                              && preview.ShownUnits.Concat( preview.ShownBeforeUnits ).Sum( unit => unit.Bounds.Width ) <= preview.ViewportSize.Width;
        } );

        // Issue #591 ("Implement before/after print comparison"; "independent pane weights"): without an Original the print is
        // compared with the profile before its last change, which Before and after says it needs until there is one; and the
        // preview pane keeps its own width beside the Revision, apart from the two book sides of Compare.
        Test( "Before and after without an Original compares the profile before its last change, and the print preview pane keeps its own width",
            () =>
        {
            var studio = OpenPrintBook( 20 );
            Execute( studio, "workspace-print" );
            SettlePrintComparison( studio );
            var preview = studio.PrintPreview;
            var needs = UiText.Format( PrintSetupText.PrintCompareNeedsBasis, PrintSetupText.PrintCommandCompare );
            Check( studio.CommandUnavailable( "print-compare" ) == needs && studio.Commands[ "print-compare" ].All( control => !control.IsEnabled && Equals( ToolTip.GetTip( control ), needs ) ),
                "Before and after is offered with nothing to compare with, or does not say what it needs" );
            Execute( studio, "print-compare" );
            Check( studio.GlobalStatus.Text == needs && !preview.View.Compare, "Before and after started with nothing to compare with" );

            var earlier = studio.PrintSettings.Profile;
            // Issue #591: make the repagination visible regardless of the installed font's wrapping and line metrics.
            StatePrint( studio, ( "exactLine", PrintSettingValue.Of( 30m ) ) );
            SettlePrintComparison( studio );
            Check( studio.CommandUnavailable( "print-compare" ) is null && studio.Commands[ "print-compare" ].All( control => control.IsEnabled ), "A changed profile did not offer Before and after" );
            // Issue #698: enabling comparison restores the regular tooltip on every placed control.
            Check( studio.Commands[ "print-compare" ].All( control => Equals( ToolTip.GetTip( control ), PrintSetupText.PrintCommandCompare ) ),
                "The available print comparison still described a missing basis" );
            Execute( studio, "print-compare" );
            SettlePrintComparison( studio );
            var before = preview.Before ?? throw new InvalidOperationException( "Nothing was compared: " + preview.BeforeNote );
            Check( before.Basis == PrintComparisonBasis.EarlierProfile && before.Profile == earlier && preview.Captions[ 0 ] == UiText.Format( PrintSetupText.PrintCompareBeforeProfile, "test" )
                && !before.Pages.Same && before.Artifacts.PageCount < preview.Artifacts!.PageCount && preview.ShownBeforeUnits.Single().Image is not null,
                $"The print was not compared with the profile before the change: {before.Basis}, {before.Artifacts.PageCount} pages" );

            // The preview pane's width is its own: moving its divider changes neither the Compare widths nor the book.
            var twoWay = studio.State.TwoWayPaneWeights.ToArray();
            Execute( studio, "focus-source-divider" );
            KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
            studio.UpdateLayout();
            var weights = studio.State.PrintPreviewWeights();
            Check( weights[ 0 ] > .5 && studio.State.TwoWayPaneWeights.SequenceEqual( twoWay ), $"Resizing the print preview pane changed the Compare widths or nothing: {weights[ 0 ]}" );
            Execute( studio, "workspace-edit" );
            Execute( studio, "workspace-print" );
            studio.UpdateLayout();
            var columns = ( Grid ) studio.EditorHost.Content!;
            Check( Math.Abs( columns.ColumnDefinitions[ 0 ].ActualWidth / ( columns.ColumnDefinitions[ 0 ].ActualWidth + columns.ColumnDefinitions[ 2 ].ActualWidth ) - weights[ 0 ] ) < 0.02
                   && studio.State.PrintPreviewWeights().SequenceEqual( weights ),
                "The Print workspace did not restore the preview pane's own width" );
            studio.CloseTestSession();
        } );
    }
}
