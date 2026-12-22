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

    /// <summary>The style of the layer: a sheet without margins, each page a positioned box that starts a new sheet.</summary>
    internal static string Style( PrintPageStyle page ) => string.Create( CultureInfo.InvariantCulture,
        $"@page {{ size: {page.WidthPoints:0.####}pt {page.HeightPoints:0.####}pt; margin: 0 }} html, body {{ margin: 0; padding: 0 }} " )
        + string.Create( CultureInfo.InvariantCulture, $".{PageClass} {{ position: relative; height: {page.HeightPoints - SheetSlackPoints:0.####}pt; overflow: hidden }} " )
        + $".{PageClass} + .{PageClass} {{ break-before: page }} "
        + string.Create( CultureInfo.InvariantCulture,
            $".{HeaderClass}, .{FooterClass} {{ position: absolute; margin: 0; font-size: {FontSizePoints}pt; line-height: {LineHeight}; text-align: center; text-indent: 0; white-space: nowrap; overflow: hidden }}" );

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
            var sides = string.Create( CultureInfo.InvariantCulture,
                $"left: {PrintPageStyle.Points( margins.Left ):0.####}pt; right: {PrintPageStyle.Points( margins.Right ):0.####}pt; text-align: {Alignment( settings, index )}" );
            markup.Append( CultureInfo.InvariantCulture, $"<div class=\"{PageClass}\">" );
            Append( markup,
                HeaderClass,
                pages[ index ].Header,
                string.Create( CultureInfo.InvariantCulture,
                    $"{sides}; top: {PrintPageStyle.Points( margins.Top ) - settings.HeaderOffsetPoints - LinePoints:0.####}pt" ) );
            Append( markup,
                FooterClass,
                pages[ index ].Footer,
                string.Create( CultureInfo.InvariantCulture,
                    $"{sides}; top: {page.HeightPoints - PrintPageStyle.Points( margins.Bottom ) + settings.FooterOffsetPoints:0.####}pt" ) );
            markup.Append( "</div>" );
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

    private static void Append( StringBuilder markup, string className, string text, string style )
    {
        if ( text.Length > 0 )
        {
            markup.Append( CultureInfo.InvariantCulture, $"<p class=\"{className}\" style=\"{style}\">{WebUtility.HtmlEncode( text )}</p>" );
        }
    }
}
