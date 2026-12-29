using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.PrintModel;

/// <summary>One declaration as CSS text holds it.</summary>
/// <param name="Start">The offset of the property name.</param>
/// <param name="End">The offset after the declaration: after its semicolon, or after its value where none follows.</param>
/// <param name="Property">The property name as written.</param>
/// <param name="ValueStart">The offset of the value without leading white space.</param>
/// <param name="ValueEnd">The offset after the value without trailing white space; an importance mark is part of the value.</param>
/// <param name="Descriptor">Whether the declaration stands in an at-rule that describes something other than an element's style, such as <c>@font-face</c> or <c>@page</c>.</param>
internal readonly record struct CssSourceDeclaration( int Start, int End, string Property, int ValueStart, int ValueEnd, bool Descriptor );

/// <summary>An at-rule as CSS text holds it: its lower-case name without the at sign and the range of the whole rule.</summary>
/// <param name="Parent">The index of the at-rule this one stands in, or -1.</param>
internal readonly record struct CssSourceAtRule( string Name, int Start, int End, int Parent );

/// <summary>The selector list of a style rule as CSS text holds it, without the white space around it.</summary>
internal readonly record struct CssSourceSelectors( int Start, int End );

/// <summary>
/// Where the declarations and at-rules of a CSS text stand, found without a CSS object model so that the text around
/// them can be kept as written. Comments, strings, escapes and parentheses are honoured; nothing is interpreted, loaded or
/// run. A text whose blocks, strings, comments or parentheses do not close is still read as far as it goes and is marked
/// as not balanced.
/// </summary>
internal sealed class CssSource
{
    /// <summary>The at-rules whose block holds rules rather than declarations.</summary>
    private static readonly FrozenSet<string> GroupRules = FrozenSet.Create( StringComparer.Ordinal, "media", "supports", "document", "layer", "container", "scope", "keyframes",
        "-webkit-keyframes", "-moz-keyframes" );

    /// <summary>What the names of the at-rules end in whose rules are steps of an animation rather than style rules.</summary>
    private const string Keyframes = "keyframes";

    private readonly string _text;
    private readonly ImmutableArray<CssSourceDeclaration>.Builder _declarations = ImmutableArray.CreateBuilder<CssSourceDeclaration>();
    private readonly ImmutableArray<CssSourceAtRule>.Builder _atRules = ImmutableArray.CreateBuilder<CssSourceAtRule>();
    private readonly ImmutableArray<CssSourceSelectors>.Builder _selectors = ImmutableArray.CreateBuilder<CssSourceSelectors>();
    private int _index;

    private CssSource( string text ) => _text = text;

    /// <summary>The declarations in the order written.</summary>
    internal ImmutableArray<CssSourceDeclaration> Declarations => _declarations.ToImmutable();

    /// <summary>The at-rules in the order they start.</summary>
    internal ImmutableArray<CssSourceAtRule> AtRules => _atRules.ToImmutable();

    /// <summary>The selector lists of the style rules in the order written, those of rules nested in another style rule left out.</summary>
    internal ImmutableArray<CssSourceSelectors> Selectors => _selectors.ToImmutable();

    /// <summary>Whether every block, string, comment and parenthesis closes and no block is closed that was not open.</summary>
    internal bool Balanced { get; private set; } = true;

    /// <summary>Reads a stylesheet.</summary>
    internal static CssSource Stylesheet( string css )
    {
        var source = new CssSource( css );
        source.Rules( - 1, false );
        return source;
    }

    /// <summary>A stylesheet without its at-rules of one name.</summary>
    internal static string WithoutRules( string css, string name ) => Stylesheet( css ).AtRules
        .Where( rule => rule.Name == name )
        .OrderByDescending( rule => rule.Start )
        .Aggregate( css, static ( text, rule ) => text.Remove( rule.Start, rule.End - rule.Start ) );

    /// <summary>Reads the declarations of a style attribute.</summary>
    internal static CssSource DeclarationList( string declarations )
    {
        var source = new CssSource( declarations );
        source.Block( - 1, false, false );
        return source;
    }

    /// <summary>
    /// Issue #587 (escaped properties): a property name as a CSS parser reads it, with its escapes decoded, so that a
    /// filter or the line-height minimum treats <c>m\61rgin</c> as the <c>margin</c> the print engine sees. A hexadecimal
    /// escape takes up to six digits and one white space after them; a code point that is zero, a surrogate or beyond
    /// Unicode reads as the replacement character; a backslash before any other character stands for that character.
    /// </summary>
    internal static string PropertyName( string written )
    {
        ArgumentNullException.ThrowIfNull( written );
        var trimmed = written.Trim();
        if ( !trimmed.Contains( EscapeMark ) )
            return trimmed;
        var name = new StringBuilder( trimmed.Length );
        for ( var index = 0; index < trimmed.Length; index ++ )
        {
            if ( trimmed[ index ] != EscapeMark || index + 1 >= trimmed.Length )
            {
                name.Append( trimmed[ index ] );
                continue;
            }

            index = Unescape( trimmed, index + 1, name ) - 1;
        }

        return name.ToString();
    }

    /// <summary>The longest hexadecimal escape, in digits.</summary>
    private const int MaximumEscapeDigits = 6;

    /// <summary>The offset after the escape whose backslash stands at an offset.</summary>
    internal static int EscapeEnd( string text, int start ) => start + 1 < text.Length ? Unescape( text, start + 1, new() ) : text.Length;

    /// <summary>Appends the character of the escape whose text starts at <paramref name="start"/>, after the backslash, and returns the offset after it.</summary>
    private static int Unescape( string text, int start, StringBuilder into )
    {
        var end = start;
        while ( end < text.Length && end - start < MaximumEscapeDigits && char.IsAsciiHexDigit( text[ end ] ) )
        {
            end ++;
        }

        if ( end == start )
        {
            into.Append( text[ start ] );
            return start + 1;
        }

        var code = int.Parse( text.AsSpan( start, end - start ), NumberStyles.HexNumber, CultureInfo.InvariantCulture );
        into.Append( code is 0 or > 0x10FFFF or >= 0xD800 and <= 0xDFFF ? "�" : char.ConvertFromUtf32( code ) );
        return end < text.Length && char.IsWhiteSpace( text[ end ] ) ? end + 1 : end;
    }

    /// <summary>The line of an offset, from 1.</summary>
    internal int LineOf( int offset ) => 1 + _text.AsSpan( 0, Math.Clamp( offset, 0, _text.Length ) ).Count( '\n' );

    /// <summary>Reads rules up to the end of the text or, inside a block, up to the brace that closes it.</summary>
    private void Rules( int parent, bool nested )
    {
        while ( true )
        {
            SkipBlank();
            if ( _index >= _text.Length )
            {
                Balanced &= !nested;
                return;
            }

            if ( _text[ _index ] == '}' )
            {
                _index ++;
                if ( nested )
                    return;
                Balanced = false;
                continue;
            }

            var start = _index;
            var stop = ScanTo( ";{}" );
            var name = AtRuleName( start, stop );
            if ( stop >= _text.Length )
            {
                Balanced = false;
                return;
            }

            if ( _text[ stop ] == '}' )
            {
                // Text before a closing brace that starts no rule is skipped; the brace is read next.
                _index = stop;
                continue;
            }

            _index = stop + 1;
            var rule = - 1;
            if ( name is not null )
            {
                rule = _atRules.Count;
                _atRules.Add( new( name, start, _index, parent ) );
            }

            if ( _text[ stop ] == ';' )
                continue;
            if ( name is not null && GroupRules.Contains( name ) )
            {
                Rules( rule, true );
            }
            else
            {
                if ( name is null && ( parent < 0 || !_atRules[ parent ].Name.EndsWith( Keyframes, StringComparison.Ordinal ) ) )
                {
                    _selectors.Add( new( start, start + _text[ start .. stop ].TrimEnd().Length ) );
                }

                Block( rule < 0 ? parent : rule, name is not null, true );
            }

            if ( rule >= 0 )
            {
                _atRules[ rule ] = _atRules[ rule ] with
                {
                    End = _index
                };
            }
        }
    }

    /// <summary>Reads declarations up to the end of the text or, inside a block, up to the brace that closes it.</summary>
    private void Block( int rule, bool descriptors, bool nested )
    {
        while ( true )
        {
            SkipBlank();
            if ( _index >= _text.Length )
            {
                Balanced &= !nested;
                return;
            }

            var start = _index;
            if ( _text[ start ] is '}' or ';' )
            {
                _index ++;
                if ( _text[ start ] == ';' )
                    continue;
                if ( nested )
                    return;
                Balanced = false;
                continue;
            }

            var stop = ScanTo( ";{}" );
            if ( stop < _text.Length && _text[ stop ] == '{' )
            {
                // A rule inside a declaration block: a margin box of @page, or a nested style rule.
                var name = AtRuleName( start, stop );
                var inner = rule;
                _index = stop + 1;
                if ( name is not null )
                {
                    inner = _atRules.Count;
                    _atRules.Add( new( name, start, _index, rule ) );
                }

                Block( inner, descriptors, true );
                if ( name is not null )
                {
                    _atRules[ inner ] = _atRules[ inner ] with
                    {
                        End = _index
                    };
                }

                continue;
            }

            _index = stop < _text.Length && _text[ stop ] == ';' ? stop + 1 : stop;
            Declare( start, stop, descriptors );
        }
    }

    /// <summary>The backslash that starts a CSS escape; an escape may end with a space, so an escaped name may hold one.</summary>
    private const char EscapeMark = '\\';

    /// <summary>Lists the declaration between two offsets; text without a property and a colon is not a declaration.</summary>
    private void Declare( int start, int stop, bool descriptors )
    {
        var colon = _text.IndexOf( ':', start, stop - start );
        if ( colon <= start || _text[ start .. colon ].TrimEnd() is not { Length: > 0 } property || ( property.Any( char.IsWhiteSpace ) && !property.Contains( EscapeMark ) ) )
            return;
        var valueStart = colon + 1;
        while ( valueStart < stop && char.IsWhiteSpace( _text[ valueStart ] ) )
        {
            valueStart ++;
        }

        var valueEnd = stop;
        while ( valueEnd > valueStart && char.IsWhiteSpace( _text[ valueEnd - 1 ] ) )
        {
            valueEnd --;
        }

        _declarations.Add( new( start, stop < _text.Length && _text[ stop ] == ';' ? stop + 1 : valueEnd, property, valueStart, valueEnd, descriptors ) );
    }

    /// <summary>The lower-case name of the at-rule a prelude starts, or null when the prelude starts no at-rule.</summary>
    private string? AtRuleName( int start, int stop )
    {
        if ( start >= stop || _text[ start ] != '@' )
            return null;
        var end = start + 1;
        while ( end < stop && !char.IsWhiteSpace( _text[ end ] ) && _text[ end ] is not ( '(' or '"' or '\'' or '/' or ':' ) )
        {
            end ++;
        }

        return _text[ ( start + 1 ) .. end ].ToLowerInvariant();
    }

    /// <summary>Moves past white space and comments.</summary>
    private void SkipBlank()
    {
        while ( _index < _text.Length )
        {
            if ( char.IsWhiteSpace( _text[ _index ] ) )
            {
                _index ++;
            }
            else if ( StartsComment( _index ) )
            {
                _index = CommentEnd( _index );
            }
            else
            {
                return;
            }
        }
    }

    private bool StartsComment( int index ) => index + 1 < _text.Length && _text[ index ] == '/' && _text[ index + 1 ] == '*';

    /// <summary>The offset after the comment that starts at an offset; an unclosed comment runs to the end.</summary>
    private int CommentEnd( int index )
    {
        var close = _text.IndexOf( "*/", index + 2, StringComparison.Ordinal );
        Balanced &= close >= 0;
        return close < 0 ? _text.Length : close + 2;
    }

    /// <summary>
    /// The offset of the first of the given characters that stands outside comments, strings and parentheses, from the
    /// current offset, or the length of the text. A string ends at its quote or, unclosed, at the end of its line.
    /// </summary>
    private int ScanTo( string stops )
    {
        var depth = 0;
        var index = _index;
        while ( index < _text.Length )
        {
            switch ( _text[ index ] )
            {
                case '\\':
                    index += 2;
                    break;

                case '/' when StartsComment( index ):
                    index = CommentEnd( index );
                    break;

                case '"' or '\'':
                    index = StringEnd( index );
                    break;

                case '(':
                    depth ++;
                    index ++;
                    break;

                case ')':
                    Balanced &= depth > 0;
                    depth = Math.Max( 0, depth - 1 );
                    index ++;
                    break;

                case var stop when depth == 0 && stops.Contains( stop, StringComparison.Ordinal ):
                    return index;

                default:
                    index ++;
                    break;
            }
        }

        Balanced &= depth == 0;
        return _text.Length;
    }

    /// <summary>The offset after the string that starts at an offset.</summary>
    private int StringEnd( int index )
    {
        var quote = _text[ index ];
        for ( var next = index + 1; next < _text.Length; next ++ )
        {
            if ( _text[ next ] == '\\' )
            {
                next ++;
            }
            else if ( _text[ next ] == quote )
            {
                return next + 1;
            }
            else if ( _text[ next ] == '\n' )
            {
                Balanced = false;
                return next;
            }
        }

        Balanced = false;
        return _text.Length;
    }
}
