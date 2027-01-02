using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    /// <summary>States print settings in the project's profile the way a ribbon field does, as one step kept with the project.</summary>
    private static void StatePrint( StudioWindow studio, params ( string Key, PrintSettingValue Value )[] settings ) =>
        studio.ChangePrintProfile( settings.Aggregate( studio.PrintSettings.Profile, ( profile, setting ) => PrintProfiles.Set( profile, setting.Key, setting.Value ) ), "test" );

    /// <summary>
    /// States A6 and at once A4 paper, as two quick edits do, and returns the work of the first, which the second replaces.
    /// One owner for the stale-print step of the print preview (#446) and of the print comparison (#591).
    /// </summary>
    private static Task SupersedePrint( StudioWindow studio )
    {
        StatePrint( studio, ( "paper", PrintSettingValue.Of( "A6" ) ) );
        var superseded = studio.PrintPreviewTask;
        StatePrint( studio, ( "paper", PrintSettingValue.Of( "A4" ) ) );
        return superseded;
    }

    /// <summary>Ends a session of the preview, which has left the book, its drafts and the history as they were.</summary>
    private static void ClosePreviewed( StudioWindow studio, Dictionary<string, byte[]> revision )
    {
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ) && !studio.Session.CanUndo, "The print preview changed the book, a draft or the history" );
        studio.CloseTestSession();
    }

    private static bool PrintCommandChecked( StudioWindow studio, string id ) => studio.Commands[ id ].OfType<ToggleButton>().All( toggle => toggle.IsChecked == true )
        && studio.Commands[ id ].OfType<ToggleButton>().Any();

    /// <summary>A revision of two chapters of that many paragraphs each, open in a window 1440 wide: several A5 pages.</summary>
    private StudioWindow OpenPrintBook( int paragraphs )
    {
        var studio = OpenRevision( TwoChapterBook( Chapter( "First" ), Chapter( "Second" ) ) );
        ResizeStudio( studio, 1440 );
        return studio;

        string Chapter( string name ) => string.Concat( Enumerable.Range( 1, paragraphs ).Select( index => $"<p>{name} {index}: the quick brown fox jumps over the lazy dog and returns to the start of the line.</p>" ) );
    }

    // Issue #446 ("Use same immutable paginated and imposed artifacts for preview/output, independent logical/sheet view
    // and profile, thumbnail list actual count, page/sheet side navigation, range and zoom/actual size with calibrated
    // limitations; trim/media/bleed/hard margins and guides separate, warnings on impossible layout, no clipping. Test
    // same layout PDF inspection, booklet preserved on view change, all pages, long books, narrow widths and cancel/stale
    // results."): the Print workspace shows the print of the revision beside it; the preview commands change only the
    // view; a changed profile lays the print out again and only the newest result is shown.
    [ AvaloniaFact( DisplayName = "The print preview shows every page and sheet side of the same print PDFs, steps and scales without clipping, draws separate guides and replaces stale prints" ) ]
    public void PrintPreviewChecks()
    {
        // Sixty paragraphs a chapter: enough pages for spreads, a grid and a booklet.
        var studio = OpenPrintBook( 60 );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-print" );
        studio.UpdateLayout();
        var preview = studio.PrintPreview;
        Assert.True( TopLevel.GetTopLevel( preview ) == studio && preview.IsEffectivelyVisible, "The Print workspace does not show the print preview" );
        Pump( studio.WhenIdleAsync() );
        Pump( preview.ImagesTask );
        studio.UpdateLayout();

        // The preview shows the artifacts themselves: the PDF has the pages the layout counted, and every one has a thumbnail.
        var print = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );
        using ( var pdf = new MemoryStream( [ .. print.PagesPdf ] ) )
        {
            Assert.True( print.PageCount > 2 && PdfRasterizer.PageCount( pdf ) == print.PageCount && preview.ThumbnailCount == print.PageCount && preview.Plan!.PageCount == print.PageCount,
                $"The preview does not list the pages of the print PDF: {print.PageCount} pages, {preview.ThumbnailCount} thumbnails" );
        }

        var first = preview.ShownUnits.FirstOrDefault() ?? throw new InvalidOperationException( "No page is shown: " + preview.Message );
        Assert.True( preview.Message is null && preview.ShownUnits is [ { Unit: 0 } ] && first.Image is not null && preview.SelectedThumbnail == 0
            && preview.StatusText.Contains( UiText.Format( PrintSetupText.PrintPreviewPageOf, 1, print.PageCount ), StringComparison.Ordinal ),
            "The first page is not shown with its image and its place: " + preview.StatusText );

        // Every preview command runs, and the ones that state the view show it.
        string[] commands = [ "print-view-single", "print-view-facing", "print-view-multiple", "print-fit-page", "print-actual-size", "print-previous-page", "print-next-page", "print-margin-guides",
            "print-view-logical", "print-view-sheet" ];
        Assert.True( commands.All( id => studio.CommandUnavailable( id ) is null && studio.Commands[ id ].All( control => control.IsEnabled ) ), "A print preview command is not available" );
        Assert.True( PrintCommandChecked( studio, "print-view-single" ) && PrintCommandChecked( studio, "print-fit-page" ) && PrintCommandChecked( studio, "print-margin-guides" )
            && PrintCommandChecked( studio, "print-view-logical" ) && !PrintCommandChecked( studio, "print-view-facing" ) && !PrintCommandChecked( studio, "print-view-sheet" ),
            "The preview commands do not show the default view" );

        Assert.True( Fitted() && preview.ShownPercent >= PrintPreviewScale.MinimumPercent, $"The fitted page is clipped: {first.Bounds.Size} in {preview.ViewportSize}" );
        Assert.True( first.GuidesShown && first.Guides.Select( guide => guide.Kind ).SequenceEqual( [ PrintGuideKind.Bleed, PrintGuideKind.Text, PrintGuideKind.Trim ] )
            && first.Guides.Single( guide => guide.Kind == PrintGuideKind.Trim ).Box is { Left: 0, Top: 0 } trim && trim.Width == print.PageWidthMicrometers
            && trim.Contains( first.Guides.Single( guide => guide.Kind == PrintGuideKind.Text ).Box ) && first.GuideBounds( first.Guides[ 2 ] ).Width is var drawn && Math.Abs( drawn - first.Bounds.Width ) < 1,
            "The guides of a page are not its bleed, text area and trim at the page's scale" );
        SaveCapture( studio, "print-preview-page-guides.png" );
        Execute( studio, "print-margin-guides" );
        Assert.True( preview.ShownUnits.All( unit => !unit.GuidesShown ) && !PrintCommandChecked( studio, "print-margin-guides" ), "Margin guides did not hide the guides" );
        Execute( studio, "print-margin-guides" );

        // #712. Retiring an in-flight stage must not clear the shared thumbnail or publish a late bitmap to the old page.
        preview.Change( ( view, _ ) => view with
        {
            Page = print.PageCount - 1
        } );
        var retired = Assert.Single( preview.ShownUnits );
        preview.Change( ( view, _ ) => view with
        {
            Page = 0
        } );
        Pump( preview.ImagesTask );
        Assert.Null( retired.Image );
        Assert.NotNull( Assert.Single( preview.ShownUnits ).Image );
        Assert.Equal( 0, preview.SelectedThumbnail );

        // Stepping moves by group and the status, the thumbnails and the commands follow.
        Execute( studio, "print-next-page" );
        Assert.True( preview.View.Page == 1 && preview is { ShownUnits: [ { Unit: 1 } ], SelectedThumbnail: 1 } && studio.GlobalStatus.Text == preview.StatusText
               && preview.StatusText.Contains( UiText.Format( PrintSetupText.PrintPreviewPageOf, 2, print.PageCount ), StringComparison.Ordinal ),
            "Next page did not show the second page: " + preview.StatusText );
        Execute( studio, "print-view-facing" );
        studio.UpdateLayout();
        Assert.True( preview.ShownUnits.Select( unit => unit.Unit ).SequenceEqual( [ 1, 2 ] ) && PrintCommandChecked( studio, "print-view-facing" ) && !PrintCommandChecked( studio, "print-view-single" ) && Fitted(),
            "Facing pages did not show the spread of the second and third page, fitted" );
        Pump( preview.ImagesTask );
        SaveCapture( studio, "print-preview-facing.png" );
        Execute( studio, "print-previous-page" );
        Assert.True( preview is { ShownUnits: [ { Unit: 0 } ], View.Page: 0 }, "The first spread is not the first page alone" );
        Execute( studio, "print-previous-page" );
        Assert.True( preview.View.Page == 0, "Stepping before the first page left the print" );
        Execute( studio, "print-view-multiple" );
        studio.UpdateLayout();
        Assert.True( preview.ShownUnits.Count == Math.Min( print.PageCount, PrintPreviewPlan.MultipleUnits ) && Fitted(), "Multiple pages did not show a fitted grid: " + preview.ShownUnits.Count );
        Pump( preview.ImagesTask );
        SaveCapture( studio, "print-preview-multiple.png" );

        // Actual size is the paper's size on a truthful display, and says so; fitting returns.
        Execute( studio, "print-view-single" );
        Execute( studio, "print-actual-size" );
        studio.UpdateLayout();
        Assert.True( preview.ShownPercent == PrintPreviewScale.ActualSizePercent && Math.Abs( preview.ShownUnits[ 0 ].Bounds.Width - print.PageWidthPoints * PrintPreviewScale.PixelsPerPoint ) < 1
            && preview.ProblemText.Contains( PrintSetupText.PrintPreviewActualSizeNote, StringComparison.Ordinal ) && PrintCommandChecked( studio, "print-actual-size" ) && !PrintCommandChecked( studio, "print-fit-page" ),
            "Actual size is not the size of the paper with its limitation stated: " + preview.ShownPercent );
        Execute( studio, "print-fit-page" );
        studio.UpdateLayout();
        Assert.True( Fitted() && PrintCommandChecked( studio, "print-fit-page" ), "Fit page did not fit the page again" );

        // Narrow window: the fitted page still lies inside whatever viewport is left.
        ResizeStudio( studio, 480 );
        studio.UpdateLayout();
        Assert.True( preview.ViewportSize.Width <= 0 || Fitted(), $"A narrow window clips the fitted page: {preview.ShownUnits[ 0 ].Bounds.Size} in {preview.ViewportSize}" );
        ResizeStudio( studio, 1440 );
        studio.UpdateLayout();

        // A booklet on a sheet whose printer margins cut into the pages cannot be printed: the sheet view says so and shows nothing scaled.
        StatePrint( studio, ( "imposition", PrintSettingValue.Of( "booklet" ) ), ( "sheetPaper", PrintSettingValue.Of( "A4" ) ), ( "paper", PrintSettingValue.Of( "A5" ) ) );
        Assert.True( preview.Stale && preview.Artifacts == print, "A changed profile did not mark the shown print as stale while the new one is made" );
        Pump( studio.WhenIdleAsync() );
        var booklet = preview.Artifacts!;
        Assert.True( !preview.Stale && booklet != print && booklet.Sheets.Settings.Kind == PrintImpositionKind.Booklet, "The print was not laid out again for the changed profile" );
        Execute( studio, "print-view-sheet" );
        if ( booklet.Sheets.Problems.Contains( PrintImpositionProblem.PagesDoNotFitSheet ) )
        {
            // Issue #591 ("review default unimposable-sheet message"): the warning states what the two A5 pages need side by
            // side (296 × 210 mm) and what the A4 sheet within its 3 mm printer margins offers (291 × 204 mm), instead of the
            // bare statement 3f59a5c0 (#446) checked here; beside the pages the same numbers are a short note without the remedies.
            Assert.True( booklet.SheetsPdf.IsEmpty && preview.Message == UiText.Format( PrintSetupText.PrintPreviewPagesDoNotFitSheet, 296, 210, 291, 204 ) && preview.ShownUnits.Count == 0,
                "Sheets that cannot be printed were shown instead of the warning: " + preview.Message );
            Execute( studio, "print-view-logical" );
            Assert.True( preview.Message is null && preview.ProblemText.Contains( UiText.Format( PrintSetupText.PrintPreviewSheetsDoNotFit, 296, 210, 291, 204 ), StringComparison.Ordinal )
                && !preview.ProblemText.Contains( UiText.Format( PrintSetupText.PrintPreviewPagesDoNotFitSheet, 296, 210, 291, 204 ), StringComparison.Ordinal ),
                "The page view does not note the sheets with their numbers, or repeats the whole warning" );
            StatePrint( studio, ( "hardMargin", PrintSettingValue.Of( 0m ) ) );
            Pump( studio.WhenIdleAsync() );
            booklet = preview.Artifacts!;
            Execute( studio, "print-view-sheet" );
        }

        // The sheet view shows every side of the imposed PDF; changing the view keeps the booklet and the place.
        Pump( preview.ImagesTask );
        studio.UpdateLayout();
        using ( var pdf = new MemoryStream( [ .. booklet.SheetsPdf ] ) )
        {
            Assert.True( booklet.Sheets.Problems.IsEmpty && PdfRasterizer.PageCount( pdf ) == booklet.Sheets.Sides.Length && preview.ThumbnailCount == booklet.Sheets.Sides.Length
                && preview.View.Surface == PrintPreviewSurface.Sheets && PrintCommandChecked( studio, "print-view-sheet" ) && !PrintCommandChecked( studio, "print-view-logical" ),
                $"The sheet view does not list the sides of the imposed PDF: {booklet.Sheets.Sides.Length} sides, {preview.ThumbnailCount} thumbnails" );
        }

        // Issue #419 ("preview sheet sides", "blank padding"): paper is white in every theme and so is the strip of thumbnails in the light ones,
        // where a blank side was only its number. Every thumbnail has the edge of its paper, close around its image but for the rounding of the layout to whole pixels.
        Border[] papers = [ .. preview.GetVisualDescendants().OfType<ListBoxItem>().Select( row => row.GetVisualDescendants().OfType<Border>().Single( border => border.Child is Image ) ) ];
        Assert.True( papers.Length > 0 && papers.All( paper => paper is { BorderBrush: not null, Opacity: 1 } && paper.BorderThickness == new Thickness( 1 ) && paper.Child!.Bounds.Width > 0
            && paper.Bounds.Width - paper.Child.Bounds.Width is >= 2 and < 3 && paper.Bounds.Height - paper.Child.Bounds.Height is >= 2 and < 3 ),
            "A thumbnail of a sheet side does not show the edge of its paper: " + string.Join( "; ", papers.Select( paper => $"{paper.Bounds.Size} around {paper.Child!.Bounds.Size}" ) ) );

        var side = preview.ShownUnits.Single();
        Assert.True( side.Guides.Count( guide => guide.Kind == PrintGuideKind.Printable ) == 1 && side.Guides.Count( guide => guide.Kind == PrintGuideKind.Trim ) == 2 && Fitted()
            && Math.Abs( side.Bounds.Width / side.Bounds.Height - booklet.SheetWidthPoints / booklet.SheetHeightPoints ) < 0.01,
            "A sheet side is not shown at the sheet's proportions with its printable area and the trim of both pages" );
        SaveCapture( studio, "print-preview-sheet-side.png" );
        Execute( studio, "print-next-page" );
        var onSide = preview.View;
        Execute( studio, "print-view-logical" );
        Execute( studio, "print-view-facing" );
        Execute( studio, "print-view-sheet" );
        Assert.True( preview.View.Side == onSide.Side && preview.View.Page == onSide.Page && preview.Artifacts == booklet && booklet.Sheets.Settings.Kind == PrintImpositionKind.Booklet
            && PrintProfiles.Value( studio.PrintSettings.Profile, "imposition" ).Text == "booklet" && preview.ShownUnits.Count == 2,
            "Changing the view lost the place, the booklet or the print" );

        // Two quick changes: only the print of the last one is shown. Leaving the workspace stops the work on a third.
        Execute( studio, "print-view-logical" );
        Execute( studio, "print-view-single" );
        var superseded = SupersedePrint( studio );
        Pump( superseded );
        Pump( studio.WhenIdleAsync() );
        var last = preview.Artifacts!;
        Assert.True( Math.Abs( last.PageWidthPoints - 595.28 ) < 1 && !preview.Stale, $"The shown print is not the one of the last profile: {last.PageWidthPoints} points wide" );
        StatePrint( studio, ( "paper", PrintSettingValue.Of( "A5" ) ) );
        Execute( studio, "workspace-edit" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( preview.Artifacts == last && TopLevel.GetTopLevel( preview ) is null, "Work on a print went on after its workspace was left, or the preview stayed in the Edit workspace" );

        // Back in Print the preview lays out the profile as it stands now.
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( TopLevel.GetTopLevel( preview ) == studio && Math.Abs( preview.Artifacts!.PageWidthPoints - 419.53 ) < 1, "Returning to Print did not show the print of the current profile" );
        ClosePreviewed( studio, revision );
        return;

        // A fitted page lies whole inside the viewport, and its guides are separate boxes: bleed, text area and trim.
        bool Fitted() => preview.ShownUnits.All( unit => unit.Bounds.Width > 0 && unit.Bounds.Width <= preview.ViewportSize.Width && unit.Bounds.Height <= preview.ViewportSize.Height );
    }
}
