using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>The printed label of the marker before the caret and the label that follows it, when one can be derived.</summary>
public sealed record PageLabelSuggestion( string? Previous, string? Next );

/// <summary>
/// Derives the next printed page label from the preceding marker in reading order. Arabic numbers keep their width,
/// Roman numerals keep their case, and any other label offers no guess, so the user enters it explicitly.
/// </summary>
public static partial class PageLabels
{
    private const int MaximumRoman = 3999;

    private static readonly ( int Value, string Numeral )[] RomanNumerals =
    [
        ( 1000, "m" ),
        ( 900, "cm" ),
        ( 500, "d" ),
        ( 400, "cd" ),
        ( 100, "c" ),
        ( 90, "xc" ),
        ( 50, "l" ),
        ( 40, "xl" ),
        ( 10, "x" ),
        ( 9, "ix" ),
        ( 5, "v" ),
        ( 4, "iv" ),
        ( 1, "i" )
    ];

    /// <summary>
    /// Finds the last marker before the caret in <paramref name="source"/>, or else in the documents that precede it, and
    /// proposes the label after it.
    /// </summary>
    public static PageLabelSuggestion Suggest( IEnumerable<string> precedingSources, string source, int caret, CancellationToken ct = default )
    {
        var previous = Labels( source, ct ).Where( marker => marker.End <= caret ).Select( marker => marker.Label ).LastOrDefault()
            ?? precedingSources.Reverse().Select( text => Labels( text, ct ).Select( marker => marker.Label ).LastOrDefault() ).FirstOrDefault( label => label is not null );
        return new( previous, previous is null ? "1" : Next( previous ) );
    }

    public static string? Next( string label )
    {
        if ( Digits().IsMatch( label ) && long.TryParse( label, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) )
            return ( number + 1 ).ToString( new string( '0', label.Length ), CultureInfo.InvariantCulture );
        if ( RomanValue( label ) is { } value && value < MaximumRoman )
        {
            var next = Roman( value + 1 );
            return HasNoLowercase( label ) ? next.ToUpperInvariant() : next;
        }

        return null;
    }

    /// <summary>Whether a label keeps one letter case, as a Roman page numeral is written either in capitals or in small letters.</summary>
    private static bool HasNoLowercase( string label ) => !label.Any( char.IsLower );

    private static bool HasNoUppercase( string label ) => !label.Any( char.IsUpper );

    private static int? RomanValue( string label )
    {
        if ( label.Length == 0 || !( HasNoUppercase( label ) || HasNoLowercase( label ) ) )
            return null;
        var lower = label.ToLowerInvariant();
        var value = 0;
        var rest = lower;
        foreach ( var ( amount, numeral ) in RomanNumerals )
        {
            while ( rest.StartsWith( numeral, StringComparison.Ordinal ) )
            {
                value += amount;
                rest = rest[ numeral.Length .. ];
            }
        }

        return rest.Length == 0 && value > 0 && Roman( value ) == lower ? value : null;
    }

    private static string Roman( int value )
    {
        var result = new System.Text.StringBuilder();
        foreach ( var ( amount, numeral ) in RomanNumerals )
        {
            while ( value >= amount )
            {
                result.Append( numeral );
                value -= amount;
            }
        }

        return result.ToString();
    }

    private static IEnumerable<( int End, string Label )> Labels( string source, CancellationToken ct )
    {
        IEnumerable<SourceElement> elements;
        try
        {
            elements = SourceXml.Read( source, ct ).ToArray();
        }
        catch ( System.Xml.XmlException )
        {
            yield break;
        }

        foreach ( var marker in elements.Where( SourcePageMarkers.IsMarker ) )
        {
            var label = marker.Attribute( MarkupAttributes.AriaLabel, "" ) ?? marker.Attribute( MarkupAttributes.Title, "" ) ?? marker.Attribute( MarkupAttributes.DataPage, "" )
                ?? Tags().Replace( marker.Empty ? "" : source[ marker.OpenEnd .. marker.CloseStart ], "" ).Trim();
            if ( label.Length > 0 )
            {
                yield return ( marker.End, label );
            }
        }
    }

    [ GeneratedRegex( "^[0-9]+$" ) ]
    private static partial Regex Digits();

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();
}
