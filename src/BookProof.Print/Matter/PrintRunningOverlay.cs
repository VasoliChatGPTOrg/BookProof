using System.Globalization;
using System.Net;

namespace Vipl.BookProof.Print;

/// <summary>
/// The headers and footers of a print as a layer of their own (#459): one page for each page of the book's layout,
/// empty but for the header above the text area and the footer below it. The engine lays the layer out and paints each
/// of its pages over the page of the book, so the running text takes no part in the pagination of the book and is set
/// with the same fonts and shaping as any other text.
/// </summary>
internal static class PrintRunningOverlay
{
    /// <summary>The size of running text, in points, and the height of its one line as a multiple of that size.</summary>
    private const double FontSizePoints = 9, LineHeight = 1.2;

    /// <summary>How much shorter than the sheet a page of the layer is, in points, so that rounding never pushes it onto a second sheet.</summary>
    private const double SheetSlackPoints = 1;

    private const string PageClass = "p", HeaderClass = "h", FooterClass = "f";

    /// <summary>The height one line of running text needs in a margin, in points.</summary>
    private static double LinePoints => FontSizePoints * LineHeight;

    /// <summary>Whether the margins of both kinds of page have room for a line at the offset from the text area, clear of a binding along the top (#416).</summary>
    internal static bool Fits( PrintPageStyle page, double offsetPoints, bool header ) => new[] { page.OddPage, page.EvenPage }
        .All( margins => PrintPageStyle.Points( header ? margins.Top - page.TopGutterMicrometers : margins.Bottom ) >= offsetPoints + LinePoints );

    /// <summary>
    /// The style of the layer: a sheet without margins, each page a box that starts a new sheet. The lines stand in the flow of their page, at
    /// margins of their own: with a single positioned box in the document the engine looks at every page again for each page it breaks, which
    /// makes the layer of a long book take minutes (#417).
    /// </summary>
    internal static string Style( PrintPageStyle page ) => string.Create( CultureInfo.InvariantCulture,
        $"@page {{ size: {page.WidthPoints:0.####}pt {page.HeightPoints:0.####}pt; margin: 0 }} html, body {{ margin: 0; padding: 0 }} " )
        + string.Create( CultureInfo.InvariantCulture, $".{PageClass} {{ height: {page.HeightPoints - SheetSlackPoints:0.####}pt; overflow: hidden }} " )
        + $".{PageClass} + .{PageClass} {{ break-before: page }} "
        + string.Create( CultureInfo.InvariantCulture,
            $".{HeaderClass}, .{FooterClass} {{ height: {LinePoints:0.####}pt; font-size: {FontSizePoints}pt; line-height: {LineHeight}; text-align: center; text-indent: 0; white-space: nowrap; overflow: hidden }}" );

    /// <summary>The layer as an XHTML document, in the language of the book and the direction it is written in (#618): one page for each of the given pages of the book, which are the ones that carry a header or a footer.</summary>
    /// <param name="pages">What the pages of the book carry, by physical position.</param>
    /// <param name="carrying">The physical positions of the pages the layer holds, in order.</param>
    /// <param name="page">The page geometry of the book's layout.</param>
    /// <param name="settings">The offsets of the header and the footer, their alignment and the binding.</param>
    /// <param name="language">The language of the book.</param>
    internal static string Xhtml( ImmutableArray<PrintRunningPage> pages, IReadOnlyList<int> carrying, PrintPageStyle page, PrintRunningSettings settings, string? language )
    {
        var markup = new StringBuilder( "<html xmlns=\"" + XmlNamespaces.Xhtml + "\"" );
        if ( !string.IsNullOrWhiteSpace( language ) )
        {
            markup.Append( CultureInfo.InvariantCulture, $" lang=\"{WebUtility.HtmlEncode( language )}\"" );
            if ( TextDirection.IsRightToLeftLanguage( language ) )
            {
                markup.Append( " dir=\"" + TextDirection.RightToLeft + "\"" );
            }
        }

        markup.Append( "><head><title></title></head><body>" );
        foreach ( var index in carrying )
        {
            // The engine numbers pages from one, and its odd pages are the right-hand ones.
            var margins = index % 2 == 0 ? page.OddPage : page.EvenPage;
            var ( header, footer ) = ( pages[ index ].Header, pages[ index ].Footer );
            var headerTop = PrintPageStyle.Points( margins.Top ) - settings.HeaderOffsetPoints - LinePoints;
            var footerTop = page.HeightPoints - PrintPageStyle.Points( margins.Bottom ) + settings.FooterOffsetPoints;
            markup.Append( CultureInfo.InvariantCulture, $"<div class=\"{PageClass}\">" );
            Append( HeaderClass, header, headerTop );
            Append( FooterClass, footer, header.Length > 0 ? footerTop - headerTop - LinePoints : footerTop );
            markup.Append( "</div>" );
            continue;

            // A line at its distance from what stands above it on the page: the edge of the sheet, or the header for a footer below one.
            void Append( string className, string text, double distance )
            {
                if ( text.Length > 0 )
                {
                    markup.Append( CultureInfo.InvariantCulture,
                        $"<p class=\"{className}\" style=\"margin: {distance:0.####}pt {PrintPageStyle.Points( margins.Right ):0.####}pt 0 {PrintPageStyle.Points( margins.Left ):0.####}pt; text-align: {Alignment( settings, index )}\">{WebUtility.HtmlEncode( text )}</p>" );
                }
            }
        }

        return markup.Append( "</body></html>" ).ToString();
    }

    /// <summary>
    /// The side the running text of a page stands on (#590): centered, or mirrored on facing pages toward the outer edge or
    /// the binding. The first page is a right-hand page unless the book is bound on the right.
    /// </summary>
    private static string Alignment( PrintRunningSettings settings, int pageIndex )
    {
        var rightHand = pageIndex % 2 == 0 != settings.BoundRight;
        return settings.PageMap.Alignment switch
        {
            PrintRunningAlignment.Outside => rightHand ? "right" : "left",
            PrintRunningAlignment.Inside => rightHand ? "left" : "right",
            _ => "center"
        };
    }
}
