namespace Vipl.BookProof.Formatting;

/// <summary>
/// The geometry of the cards in a gallery. The names that the program gives its own styles and book themes are whole in every
/// interface language (#709). A longer name that comes from the book ends in an ellipsis, and its tip shows it whole.
/// </summary>
internal static class GalleryCards
{
    private const string WidthMetric = "StyleGallery.Card.Width";

    /// <summary>The width of every card of a gallery with these names; never less than what the design states.</summary>
    /// <param name="names">The names of the program's own entries in the interface language.</param>
    /// <param name="fontSize">The size of the names, when it is not the size of ordinary text.</param>
    public static double Width( IEnumerable<string> names, double? fontSize = null ) =>
        Math.Max( StudioLayout.Number( WidthMetric ), Math.Ceiling( names.Max( name => TextWidth( name, fontSize ) ) ) + StudioLayout.Number( "StyleGallery.Card.NameInset" ) );

    /// <summary>Makes the cards of a strip this wide.</summary>
    public static void Resize( Control strip, double width ) => StudioLayout.Replace( strip, WidthMetric, width );

    /// <summary>How many of the columns of an expanded gallery fit beside each other in its panel.</summary>
    public static int Columns( int most, double panelWidth, double cardWidth )
    {
        var margin = StudioLayout.Metric<Thickness>( "StyleGallery.Expanded.CardMargin" );
        return Math.Clamp( ( int ) ( panelWidth / ( cardWidth + margin.Left + margin.Right ) ), 1, most );
    }
}
