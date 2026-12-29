using System.Text;

namespace Vipl.BookProof.PrintModel;

/// <summary>One compound of a selector: the simple selectors for one element, and the combinator before them.</summary>
/// <param name="Combinator">The combinator that joins the compound to the one before it; a space for the first compound and for a descendant.</param>
/// <param name="Start">The offset of the compound in the selector.</param>
/// <param name="Type">The type name the compound starts with, <c>*</c>, or an empty text where it names no type.</param>
/// <param name="Conditions">The rest of the compound: its classes, IDs, attributes, pseudo-classes and pseudo-elements.</param>
internal readonly record struct CssCompound( char Combinator, int Start, string Type, string Conditions )
{
    /// <summary>The offset after the type name.</summary>
    internal int ConditionsStart => Start + Type.Length;

    /// <summary>Whether the compound can be the element of a type: it names that type or none.</summary>
    internal bool CanBe( string type ) => Type is "" or CssSelector.AnyType || Names( type );

    internal bool Names( string type ) => Type.Equals( type, StringComparison.OrdinalIgnoreCase );
}

/// <summary>
/// A selector as text and as the compounds it joins, found without interpreting any of them. Strings, attributes, escapes
/// and the arguments of pseudo-classes are honoured, so that a comma, a hash or a combinator inside one of them is no part
/// of the selector's own structure.
/// </summary>
internal sealed record CssSelector( string Text, ImmutableArray<CssCompound> Compounds )
{
    internal const string AnyType = "*";

    /// <summary>The combinator for a descendant, and the one for a child.</summary>
    internal const char Descendant = ' ', Child = '>';

    private const char EscapeMark = '\\', IdMark = '#';
    private const string CommentStart = "/*", CommentEnd = "*/";

    /// <summary>What ends a type name inside a compound.</summary>
    private const string ConditionStarts = ".#[:";

    /// <summary>The selectors of a list, without its comments and the white space around each selector.</summary>
    internal static ImmutableArray<CssSelector> List( string list )
    {
        var text = WithoutComments( list );
        var selectors = ImmutableArray.CreateBuilder<CssSelector>();
        var start = 0;
        for ( var index = 0; index <= text.Length; index = index < text.Length ? After( text, index ) : index + 1 )
        {
            if ( index < text.Length && text[ index ] != ',' )
                continue;
            selectors.Add( Read( text[ start .. index ].Trim() ) );
            start = index + 1;
        }

        return selectors.ToImmutable();
    }

    /// <summary>
    /// A text of selectors with each ID selector written as a function answers for it, those inside a pseudo-class included.
    /// The function is given the ID and its selector as written.
    /// </summary>
    internal static string ReplaceIds( string text, Func<string, string, string> replacement )
    {
        var result = new StringBuilder( text.Length );
        for ( var index = 0; index < text.Length; )
        {
            var end = text[ index ] is '(' or ')' ? index + 1 : After( text, index );
            if ( text[ index ] == IdMark && NameEnd( text, index + 1 ) is var nameEnd && nameEnd > index + 1 )
            {
                end = nameEnd;
                result.Append( replacement( CssSource.PropertyName( text[ ( index + 1 ) .. end ] ), text[ index .. end ] ) );
            }
            else
            {
                result.Append( text, index, end - index );
            }

            index = end;
        }

        return result.ToString();
    }

    /// <summary>The offset of a pseudo-class without arguments among the conditions of a compound, or -1; one inside another pseudo-class is none of them.</summary>
    internal static int IndexOfPseudoClass( string conditions, string pseudoClass )
    {
        for ( var index = 0; index < conditions.Length; index = After( conditions, index ) )
        {
            if ( string.Compare( conditions, index, pseudoClass, 0, pseudoClass.Length, StringComparison.OrdinalIgnoreCase ) == 0
                && NameEnd( conditions, index + 1 ) == index + pseudoClass.Length )
                return index;
        }

        return - 1;
    }

    private static CssSelector Read( string text )
    {
        var compounds = ImmutableArray.CreateBuilder<CssCompound>();
        for ( var index = 0; index < text.Length; )
        {
            var combinator = Descendant;
            for ( ; index < text.Length && ( char.IsWhiteSpace( text[ index ] ) || IsCombinator( text[ index ] ) ); index ++ )
            {
                combinator = IsCombinator( text[ index ] ) ? text[ index ] : combinator;
            }

            var start = index;
            var conditions = - 1;
            for ( ; index < text.Length && !char.IsWhiteSpace( text[ index ] ) && !IsCombinator( text[ index ] ); index = After( text, index ) )
            {
                conditions = conditions < 0 && ConditionStarts.Contains( text[ index ], StringComparison.Ordinal ) ? index : conditions;
            }

            conditions = conditions < 0 ? index : conditions;
            compounds.Add( new( combinator, start, text[ start .. conditions ], text[ conditions .. index ] ) );
        }

        return new( text, compounds.ToImmutable() );
    }

    private static bool IsCombinator( char character ) => character is Child or '+' or '~';

    /// <summary>The offset after the character, escape, string, attribute or parenthesis at an offset; one that does not close runs to the end.</summary>
    private static int After( string text, int index )
    {
        var close = text[ index ] switch
        {
            EscapeMark => EscapeMark,
            '"' or '\'' => text[ index ],
            '[' => ']',
            '(' => ')',
            _ => '\0'
        };
        return close switch
        {
            '\0' => index + 1,
            EscapeMark => Math.Min( text.Length, index + 2 ),
            _ => AfterClose( text, index + 1, close )
        };
    }

    /// <summary>The offset after the character that closes a string, an attribute or a parenthesis whose content starts at an offset.</summary>
    private static int AfterClose( string text, int start, char close )
    {
        var next = start;
        while ( next < text.Length && text[ next ] != close )
        {
            next = close is '"' or '\'' && text[ next ] != EscapeMark ? next + 1 : After( text, next );
        }

        return Math.Min( text.Length, next + 1 );
    }

    /// <summary>The offset after the name that starts at an offset.</summary>
    private static int NameEnd( string text, int start )
    {
        var end = start;
        while ( end < text.Length && ( char.IsLetterOrDigit( text[ end ] ) || text[ end ] is '-' or '_' or EscapeMark || !char.IsAscii( text[ end ] ) ) )
        {
            end = text[ end ] == EscapeMark ? CssSource.EscapeEnd( text, end ) : end + 1;
        }

        return end;
    }

    private static string WithoutComments( string list )
    {
        if ( !list.Contains( CommentStart, StringComparison.Ordinal ) )
            return list;
        var result = new StringBuilder( list.Length );
        for ( var index = 0; index < list.Length; )
        {
            var comment = string.CompareOrdinal( list, index, CommentStart, 0, CommentStart.Length ) == 0;
            var end = !comment ? list[ index ] is '"' or '\'' or EscapeMark ? After( list, index ) : index + 1
                : list.IndexOf( CommentEnd, index + CommentStart.Length, StringComparison.Ordinal ) is >= 0 and var close ? close + CommentEnd.Length : list.Length;
            result.Append( comment ? "" : list[ index .. end ] );
            index = end;
        }

        return result.ToString();
    }
}
