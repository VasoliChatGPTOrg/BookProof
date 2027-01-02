using SkiaSharp;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // #765. Text extraction can recover a note even when the PDF clip hides its ink. In a sparse chapter
    // the lower half of the text area contains only the separator and two identical lines of capitals.
    // The backlink has no underline, which stands apart from its raised number and would count as a line.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "The preview paints the last footnote line as tall as the first above the bottom margin" ) ]
    public void FootnoteInk()
    {
        const string chapter = """
            <p>Call<a id="ref" href="#note" epub:type="noteref"><sup>10</sup></a></p>
            <aside id="note" epub:type="footnote" style="margin: .8em 0 1em 3em; font-size: .8em"><a href="#ref" style="text-decoration: none"><sup>10</sup></a>
            MMMMMMMMMMMM<br/>MMMMMMMMMMMM</aside>
            """;
        var studio = OpenRevision( TwoChapterBook( chapter, "<p>Next chapter</p>" ) );
        var revision = Snapshot( studio.Session.Project.After! );
        StatePrint( studio, ( "sourceCss", PrintSettingValue.Of( true ) ) );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        Pump( studio.PrintPreview.ImagesTask );
        var print = Assert.IsType<PrintArtifacts>( studio.PrintPreview.Artifacts );
        var page = Assert.Single( Enumerable.Range( 0, print.PageCount ), index => print.PageTexts[ index ].Contains( "Call", StringComparison.Ordinal ) );
        const int dpi = 144;
        using var image = SKBitmap.Decode( PdfRasterizer.RenderPagePng( print.PagesPdf, page, dpi ) );
        var area = print.TextAreas[ page ];
        var heights = new List<int>();
        var height = 0;
        for ( var y = Pixels( area.Top + area.Height / 2 ); y < Pixels( area.Top + area.Height ); y ++ )
        {
            var ink = 0;
            for ( var x = Pixels( area.Left ); x < Pixels( area.Left + area.Width ); x ++ )
            {
                if ( image.GetPixel( x, y ) is { Alpha: > 128, Red: < 230 } )
                {
                    ink ++;
                }
            }
            // Ignore isolated superscript pixels and the full-width horizontal rule.
            if ( ink >= 14 && ink < Pixels( area.Width ) / 2 )
            {
                height ++;
            }
            else if ( height > 0 )
            {
                heights.Add( height );
                height = 0;
            }
        }
        if ( height > 0 )
        {
            heights.Add( height );
        }
        Assert.Equal( 2, heights.Count );
        Assert.True( heights[ 0 ] >= 6 );
        Assert.InRange( heights[ 1 ], heights[ 0 ] - 2, heights[ 0 ] + 2 );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) );
        studio.CloseTestSession();
        return;

        static int Pixels( long micrometers ) => ( int ) ( micrometers * dpi / 25_400 );
    }
}
