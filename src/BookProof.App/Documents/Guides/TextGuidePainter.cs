using System.Globalization;
using Avalonia.Media.TextFormatting;
using Vipl.BookProof.App.Shell.Geometry;

namespace Vipl.BookProof.App.Documents.Guides;

/// <summary>Draws guides against existing shaped text without adding characters or affecting its measurements.</summary>
internal static class TextGuidePainter
{
    internal static int Draw( DrawingContext context, Control host, TextLayout layout, string text, Point origin, double fontSize, TextGuideOptions? options )
    {
        if ( options is null || options is { Whitespace: false, Formatting: false } )
            return 0;
        var visible = ViewportClip.VisibleBounds( host );
        if ( visible.Width <= 0 || visible.Height <= 0 )
            return 0;
        using var clip = context.PushClip( visible );
        var glyphs = new Dictionary<string, FormattedText>();
        var drawn = 0;
        var top = origin.Y;
        foreach ( var line in layout.TextLines )
        {
            if ( top > visible.Bottom )
                break;
            if ( top + line.Height >= visible.Top )
            {
                var end = Math.Min( text.Length, line.FirstTextSourceIndex + line.Length );
                for ( var index = line.FirstTextSourceIndex; index < end; index ++ )
                {
                    if ( Glyph( text, index, options ) is { } glyph )
                    {
                        Paint( index, glyph );
                    }
                }
            }
            top += line.Height;
        }
        if ( options.Formatting )
        {
            Paint( text.Length, "¶" );
        }
        return drawn;

        void Paint( int index, string glyph )
        {
            var bounds = layout.HitTestTextPosition( index );
            var position = bounds.Position + new Vector( origin.X, origin.Y );
            if ( !new Rect( position, new Size( Math.Max( fontSize, bounds.Width ), bounds.Height ) ).Intersects( visible ) )
                return;
            if ( !glyphs.TryGetValue( glyph, out var formatted ) )
            {
                formatted = new( glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, fontSize, options.Ink );
                glyphs.Add( glyph, formatted );
            }
            context.DrawText( formatted, position );
            drawn ++;
        }
    }

    private static string? Glyph( string text, int index, TextGuideOptions options ) => text[ index ] switch
    {
        ' ' when options.Whitespace => "·",
        '\t' when options.Whitespace => "→",
        '\u00A0' when options.Whitespace => "°",
        '\u00AD' when options.Formatting => "¬",
        '\r' when options.Formatting => "↵",
        '\n' when options.Formatting && ( index == 0 || text[ index - 1 ] != '\r' ) => "↵",
        _ => null
    };
}
