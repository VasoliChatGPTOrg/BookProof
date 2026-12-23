using PeachDrawing.PDF;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #418 ("print ranges"; "shared layout artifact"; "output same page count/positions as preview"; "no source changes") with the
    // approved V17, Print › Output, "Output range", in the application: choosing Selection in the ribbon leads to the inspector's
    // field for its pages. Typing them keeps the print of the preview: the status line names what is written, and the pages that
    // are not are listed pale. Export PDF writes just those pages, which read as they do in the whole print, and Preflight
    // describes the same part. The ribbon's All pages brings the whole print back, byte for byte.
    [ AvaloniaFact( DisplayName = "The ribbon's page range leads to its field, the preview marks what is not written, and Export PDF and Preflight take just those pages" ) ]
    public void WritesPageRange() => PrintBookCheck( [ ( "paper", PrintSettingValue.Of( "A6" ) ) ],
        ( studio, preview ) =>
        {
            var ( panel, print ) = ( studio.PrintSettings, preview.Artifacts! );
            SelectRibbonPage( studio, StudioRibbonTab.PrintOutput );
            Choose( "selection" );
            Assert.True( panel.ShownCategory == PrintSettingCategory.SheetAndBinding && panel.Editor( PrintOutputRange.SelectionKey ) is TextBox { IsEffectivelyVisible: true, IsKeyboardFocusWithin: true },
                "Choosing a selection did not lead to the field for its pages: " + panel.ShownCategory + " / " + TopLevel.GetTopLevel( studio )?.FocusManager.GetFocusedElement() );
            ( ( TextBox ) panel.Editor( PrintOutputRange.SelectionKey )! ).Text = "2-3";
            SettlePrintPreview( studio );
            Assert.True( !preview.Stale && preview.Artifacts == print && preview.StatusText.Contains( UiText.Format( PrintSetupText.PrintPreviewWritesPages, "2\u20133" ), StringComparison.Ordinal ),
                "Stating the pages laid the print out again, or the preview does not name them: " + preview.StatusText );
            Assert.True( Paleness().Take( 4 ).SequenceEqual( [ true, false, false, true ] ), "The pages that are not written are not listed pale: " + string.Join( " ", Paleness() ) );
            SaveCapture( studio, "print-page-range.png" );

            PrintPreflightReport? described = null;
            studio.DialogAnswers.PrintPreflight = report =>
            {
                described = report;
                return Task.FromResult( new PrintPreflightChoice( PrintPreflightAction.Close ) );
            };
            Execute( studio, "print-preflight" );
            Assert.True( described is { CanWrite: true, OutputPages: 2, Inspection.Pages.Length: 2 }
                && described.Items.Any( item => item.Message == UiText.Format( PrintSetupText.PrintPreflightPageRange, "2\u20133", 2, print.PageCount ) ),
                "The preflight does not describe the two pages: " + described.ToText() );

            var pdf = Path.Combine( TempDirectory, "print-range.pdf" );
            studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( pdf );
            var ( whole, part ) = ( PdfPageSource.Open( [ .. print.PagesPdf ] ), PdfPageSource.Open( Export() ) );
            Assert.True( part.PageCount == 2 && Enumerable.Range( 0, 2 ).All( page => part.GetText( page ).Text is { Length: > 0 } text && text == whole.GetText( page + 1 ).Text ),
                $"Export PDF did not write pages 2 and 3 of the print but {part.PageCount} pages: " + studio.GlobalStatus.Text );
            Assert.True( studio.GlobalStatus.Text!.StartsWith( UiText.Format( PrintSetupText.PrintPdfExportedPageRange, "2\u20133", "print-range.pdf" ), StringComparison.Ordinal ),
                "The status does not name the written pages: " + studio.GlobalStatus.Text );

            Choose( "all-pages" );
            Assert.True( !Paleness().Contains( true ) && Export().SequenceEqual( print.PagesPdf ) && preview.Artifacts == print, "All pages did not bring back the whole print" );
            return;

            void Choose( string pages )
            {
                SetPrintField( studio, "print-page-range", PrintSettingValue.Of( pages ) );
                SettlePrintPreview( studio );
            }

            byte[] Export()
            {
                Execute( studio, "print-export-pdf" );
                Pump( studio.WhenIdleAsync() );
                return File.ReadAllBytes( pdf );
            }

            bool[] Paleness() =>
                [ .. preview.GetVisualDescendants().OfType<ListBox>().First().GetVisualDescendants().OfType<Image>().Where( image => image.Source is not null ).Select( image => ( ( Border ) image.Parent! ).Opacity < 1 ) ];
        } );

    // Issue #418 (approved V17 "Output range"; "UI screenshots"): the Output ribbon, the inspector's fields for the range and the preview
    // whose pages outside the range are pale, rendered for review in every theme.
    internal void CapturePrintOutputRange( GuiCaptureReport report ) => CapturePrintInspector( report,
        "print-page-range",
        studio =>
        {
            StatePrint( studio, ( "paper", PrintSettingValue.Of( "A6" ) ), ( PrintOutputRange.PagesKey, PrintSettingValue.Of( "selection" ) ), ( PrintOutputRange.SelectionKey, PrintSettingValue.Of( "2-3, 5" ) ) );
            SelectRibbonPage( studio, StudioRibbonTab.PrintOutput );
            Execute( studio, "print-page-range" );
        },
        studio =>
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.SheetAndBinding, PrintOutputRange.SelectionKey, false );
            CheckPrintFieldLabelsFit( studio, PrintSettingCategory.SheetAndBinding );
            SettlePrintPreview( studio );
            Assert.True( studio.PrintPreview.StatusText.Contains( UiText.Format( PrintSetupText.PrintPreviewWritesPages, "2\u20133, 5" ), StringComparison.Ordinal ), "The capture of a page range does not name it: " + studio.PrintPreview.StatusText );
        },
        () => OpenPrintBook( 40 ) );
}
