namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #618 ("`page-progression-direction="rtl"` orders reading columns and page sheets from right to left"), the print: the
    // facing pages of a Hebrew book open from the right, so the first page stands alone on the left of the spine and page 2 on the
    // right of page 3, and the thumbnails keep their order. The inspector says that the binding edge comes from the direction of
    // the pages, and a profile that states the edge wins. Neither changes a byte of the book.
    [ AvaloniaFact( DisplayName = "The facing pages of a right-to-left book open from the right, and its binding edge comes from the book until the profile states one" ) ]
    public void RightToLeftPrintSpreads()
    {
        var studio = OpenRightToLeftPrint();
        var revision = Snapshot( studio.Session.Project.After! );
        var ( preview, panel ) = ( studio.PrintPreview, studio.PrintSettings );
        Execute( studio, "print-view-facing", "print-previous-page", "print-binding-edge" );
        SettlePrintPreview( studio );
        Assert.True( Left( 0 ) + PageWidth() <= Spine() + 1 && preview.ShownUnits.Count == 1, $"The first page does not stand on the left of the spine: {Left( 0 )} of {Spine()}" );

        Execute( studio, "print-next-page" );
        SettlePrintPreview( studio );
        Assert.True( preview.ShownUnits.Select( unit => unit.Unit ).Order().SequenceEqual( [ 1, 2 ] ) && Math.Abs( Left( 1 ) - Spine() ) < 1 && Math.Abs( Left( 2 ) + PageWidth() - Spine() ) < 1,
            "The second page does not face the third from the right" );
        SaveCapture( studio, "print-preview-right-to-left.png" );

        var binding = PrintSettingRegistry.Find( PrintMargins.BindingKey )!;
        var ( right, left ) = ( PrintSettingText.Value( binding, PrintSettingValue.Of( "right" ) ), PrintSettingText.Value( binding, PrintSettingValue.Of( "left" ) ) );
        Assert.True( panel.StateOf( PrintMargins.BindingKey ) == UiText.Format( PrintSetupText.PrintSettingStateFromPageDirection, right )
            && panel.BookStyle.Text!.EndsWith( PrintSetupText.PrintSettingsPagesRightToLeft, StringComparison.Ordinal ),
            "The inspector does not say where the binding edge comes from: " + panel.StateOf( PrintMargins.BindingKey ) + " / " + panel.BookStyle.Text );

        StatePrint( studio, ( PrintMargins.BindingKey, PrintSettingValue.Of( "left" ) ) );
        SettlePrintPreview( studio );
        Assert.True( Math.Abs( Left( 2 ) - Spine() ) < 1 && panel.StateOf( PrintMargins.BindingKey ) == UiText.Format( PrintSetupText.PrintSettingStateOverridesPageDirection, right ),
            $"A stated {left} edge does not win over the direction of the pages: " + panel.StateOf( PrintMargins.BindingKey ) );
        Assert.True( BookUntouched( studio, revision ), "Printing a right-to-left book changed it" );
        return;

        double PageWidth() => preview.ShownUnits[ 0 ].Bounds.Width;
        double Left( int unit ) => preview.ShownUnits.Single( shown => shown.Unit == unit ).TranslatePoint( default, Spread() )!.Value.X;
        double Spine() => Spread().Bounds.Width / 2;
        Grid Spread() => ( Grid ) preview.ShownUnits[ 0 ].Parent!;
    }

    // Issue #618 ("tests with an Arabic or Hebrew sample"; native visual evidence): the first spread of the same book beside the
    // inspector's binding edge, rendered for review in every theme.
    internal void CapturePrintRightToLeft( GuiCaptureReport report )
    {
        var studio = OpenRightToLeftPrint();
        Execute( studio, "print-view-facing", "print-binding-edge" );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            studio.PrintSettings.Reveal( PrintSettingCategory.PageSetup, PrintMargins.BindingKey, false );
            CheckPrintFieldLabelsFit( studio, PrintSettingCategory.PageSetup );
            SettlePrintPreview( studio );
            Assert.True( studio.PrintPreview.ShownUnits.Count == 2, "The capture of a right-to-left print does not show a spread" );
            report.Add( studio, "print-right-to-left-" + theme, "panel", theme );
        }
    }

    /// <summary>
    /// The print of a Hebrew revision of two chapters whose spine progresses from the right, with generated contents at its
    /// beginning, page numbers at the outer edge and more space along the spine, in a window 1440 wide.
    /// </summary>
    private StudioWindow OpenRightToLeftPrint()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", Chapter( "ראשון" ) ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", Chapter( "שני" ) ) );
        EditPackage( book,
            ( package, ns ) =>
            {
                package.Descendants( ns + "spine" ).Single().SetAttributeValue( "page-progression-direction", "rtl" );
                package.Descendants().Single( element => element.Name.LocalName == "language" ).Value = "he";
            } );
        var studio = OpenRevision( Completed( Task.Run( async () => await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() ) ) ) );
        ResizeStudio( studio, 1440 );
        StatePrint( studio, ( "gutter", PrintSettingValue.Of( 8m ) ), ( "tocPlacement", PrintSettingValue.Of( "beginning" ) ), ( "tocMode", PrintSettingValue.Of( "generate-from-headings" ) ) );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        return studio;

        string Chapter( string name )
        {
            var paragraphs = string.Concat( Enumerable.Range( 1, 30 ).Select( index => $"<p>פסקה {index}: ספר עברי נקרא מימין לשמאל, וגם העמודים שלו נפתחים מימין לשמאל.</p>" ) );
            return $"<html xmlns='http://www.w3.org/1999/xhtml' lang='he' dir='rtl'><head><title>{name}</title></head><body><h1>פרק {name}</h1>{paragraphs}</body></html>";
        }
    }
}
