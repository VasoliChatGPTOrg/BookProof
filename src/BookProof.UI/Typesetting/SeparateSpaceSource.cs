using System.Buffers;
using System.Globalization;
using Avalonia.Media.TextFormatting;

namespace Vipl.BookProof.UI.Typesetting;

/// <summary>The text of one paragraph, whose adjacent spaces are separate runs from its first right-to-left character on.</summary>
internal sealed class SeparateSpaceSource( ITextSource source, bool rightToLeft ) : ITextSource
{
    /// <summary>
    /// The blocks of Hebrew, Arabic and the other right-to-left scripts with their presentation forms, the high surrogates of the later ones
    /// (Unicode 17, DerivedBidiClass.txt), and the marks that start right-to-left text.
    /// </summary>
    private static readonly SearchValues<char> RightToLeftText = SearchValues.Create(
        [ .. Block( '\u0590', '\u08FF' ),
            .. Block( '\uFB1D', '\uFDFF' ),
            .. Block( '\uFE70', '\uFEFE' ),
            .. Block( '\uD802', '\uD803' ),
            .. Block( '\uD83A', '\uD83B' ),
            '\u200F',
            '\u202B',
            '\u202E',
            '\u2067' ] );

    /// <summary>Whether the paragraph has had right-to-left text so far. The formatter asks for its runs in their order.</summary>
    private bool _rightToLeft = rightToLeft;

    public TextRun? GetTextRun( int textSourceIndex )
    {
        var run = source.GetTextRun( textSourceIndex );
        if ( run is not TextCharacters { Properties: { } properties } characters )
            return run;
        var text = characters.Text;
        _rightToLeft = _rightToLeft || text.Span.ContainsAny( RightToLeftText );
        return _rightToLeft && FirstSpaceBeforeSpace( text.Span ) is var length and > 0 ? new TextCharacters( text[ .. length ], properties ) : run;
    }

    /// <summary>The length of the text through the first space that another one follows, or zero.</summary>
    private static int FirstSpaceBeforeSpace( ReadOnlySpan<char> text )
    {
        for ( var index = 1; index < text.Length; index ++ )
        {
            // The two characters of a line end are one.
            if ( IsSpace( text[ index ] ) && IsSpace( text[ index - 1 ] ) && text[ ( index - 1 ) .. ( index + 1 ) ] is not "\r\n" )
                return index;
        }

        return 0;
    }

    /// <summary>What the platform counts as the white space of a line, which includes the invisible marks of direction.</summary>
    private static bool IsSpace( char character ) =>
        char.IsWhiteSpace( character ) || char.GetUnicodeCategory( character ) is UnicodeCategory.Control or UnicodeCategory.Format;

    private static IEnumerable<char> Block( char first, char last ) => Enumerable.Range( first, last - first + 1 ).Select( code => ( char ) code );
}
