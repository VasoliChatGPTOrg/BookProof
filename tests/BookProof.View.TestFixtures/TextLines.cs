using Avalonia;
using Avalonia.Controls;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>Where the lines of a text stand on a page, for checks that no edge of a viewport cuts one (#434).</summary>
public static class TextLines
{
    public static IEnumerable<( double Top, double Bottom )> Of( TextBlock text, Visual page )
    {
        var top = ( text.TranslatePoint( default, page ) ?? default ).Y + text.Padding.Top;
        foreach ( var line in text.TextLayout.TextLines )
        {
            yield return ( top, top + line.Height );
            top += line.Height;
        }
    }
}
