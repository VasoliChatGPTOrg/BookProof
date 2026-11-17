using System.Text;
using System.Text.RegularExpressions;

namespace BookProof.Core;

public sealed record SourceFormatToken( int Before, int After, int Length );
public sealed record SourceFormatEdit( int Start, string Before, string After, IReadOnlyList<SourceFormatToken> Tokens );
public sealed record FormattedSource( string Text, IReadOnlyList<SourceFormatEdit> Edits )
{
    public int MapOffset( int offset )
    {
        var delta = 0;
        foreach ( var edit in Edits )
        {
            if ( offset < edit.Start )
                break;
            if ( offset <= edit.Start + edit.Before.Length )
            {
                var relative = offset - edit.Start;
                foreach ( var token in edit.Tokens )
                {
                    if ( relative >= token.Before && relative < token.Before + token.Length )
                        return edit.Start + delta + token.After + relative - token.Before;
                }

                var next = edit.Tokens.FirstOrDefault( t=>t.Before >= relative );
                return edit.Start + delta + ( next?.After ?? edit.After.Length );
            }
            delta += edit.After.Length - edit.Before.Length;
        }
        return Math.Clamp( offset + delta, 0, Text.Length );
    }
}

/// <summary>Format tag attributes only. Text, mixed-content whitespace and opaque XML sections stay exact.</summary>
public static class SourceFormatting
{
    private static readonly Regex Attributes = new( @"[^\s=]+\s*=\s*(?:""[^""]*""|'[^']*')", RegexOptions.CultureInvariant, TimeSpan.FromSeconds( 5 ) );
    public static FormattedSource FormatXhtml( string source )
    {
        SourceBuffer.ValidateXhtml( source );
        var eol = source.Contains( "\r\n", StringComparison.Ordinal ) ? "\r\n":"\n";
        var output = new StringBuilder( source.Length );
        var edits = new List<SourceFormatEdit>( );
        var depth = 0;
        for ( var i = 0; i < source.Length; )
        {
            if ( source[ i ] != '<' )
            {
                output.Append( source[ i ++ ] );
                continue;
            }
            var end = TagEnd( source, i );
            var raw = source[ i .. end ];
            if ( raw.StartsWith( "</", StringComparison.Ordinal ) )
            {
                depth = Math.Max( 0, depth - 1 );
                output.Append( raw );
            }
            else if ( raw.StartsWith( "<!", StringComparison.Ordinal ) || raw.StartsWith( "<?", StringComparison.Ordinal ) )
            {
                output.Append( raw );
            }
            else
            {
                var nameEnd = 1;
                while ( nameEnd < raw.Length && ! char.IsWhiteSpace( raw[ nameEnd ] ) && raw[ nameEnd ] is not ( '/' or '>' ) )
                {
                    nameEnd ++;
                }

                var empty = raw.EndsWith( "/>", StringComparison.Ordinal );
                var tail = empty ? "/>":">";
                var formatted = new StringBuilder( raw[ .. nameEnd ] );
                var tokens = new List<SourceFormatToken>
                {
                    new( 0, 0, nameEnd )
                };
                var attributes = Attributes.Matches( raw[ nameEnd .. ] ).Cast<Match>( ).ToArray( );
                foreach ( var attribute in attributes )
                {
                    formatted.Append( attributes.Length > 1 ? eol + new string( ' ', Math.Min( depth + 1, 24 ) * 2 ):" " );
                    tokens.Add( new( nameEnd + attribute.Index, formatted.Length, attribute.Length ) );
                    formatted.Append( attribute.Value );
                }
                tokens.Add( new( raw.Length - tail.Length, formatted.Length, tail.Length ) );
                formatted.Append( tail );
                var value = formatted.ToString( );
                output.Append( value );
                if ( raw != value )
                {
                    edits.Add( new( i, raw, value, tokens ) );
                }

                if ( ! empty )
                {
                    depth ++;
                }
            }
            i = end;
        }
        var result = output.ToString( );
        SourceBuffer.ValidateXhtml( result );
        if ( ! Equivalent( source, result ) )
        {
            throw new InvalidDataException( "Formatting would change XML content; source was retained." );
        }

        return new( result, edits );
    }
    internal static int TagEnd( string source, int start )
    {
        if ( source.AsSpan( start ).StartsWith( "<!--" ) )
            return source.IndexOf( "-->", start + 4, StringComparison.Ordinal ) + 3;
        if ( source.AsSpan( start ).StartsWith( "<![CDATA[" ) )
            return source.IndexOf( "]]>", start + 9, StringComparison.Ordinal ) + 3;
        if ( source.AsSpan( start ).StartsWith( "<?" ) )
            return source.IndexOf( "?>", start + 2, StringComparison.Ordinal ) + 2;
        var quote = '\0';
        var brackets = 0;
        for ( var i = start + 1; i < source.Length; i ++ )
        {
            var c = source[ i ];
            if ( quote != '\0' )
            {
                if ( c == quote )
                {
                    quote = '\0';
                }

                continue;
            }
            if ( source.AsSpan( i ).StartsWith( "<!--" ) )
            {
                i = source.IndexOf( "-->", i + 4, StringComparison.Ordinal ) + 2;
                continue;
            }
            if ( c is '\'' or '"' )
            {
                quote = c;
                continue;
            }
            if ( c == '[' )
            {
                brackets ++;
            }
            else if ( c == ']' )
            {
                brackets --;
            }
            else if ( c == '>' && brackets == 0 )
                return i + 1;
        }
        throw new InvalidDataException( "An XML tag is incomplete." );
    }
    private static bool Equivalent( string before, string after )
    {
        using var left = SourceText.ReadXml( before );
        using var right = SourceText.ReadXml( after );
        while ( left.Read( ) )
        {
            if ( ! right.Read( ) || left.NodeType != right.NodeType || left.Name != right.Name || left.NamespaceURI != right.NamespaceURI || left.Value != right.Value || left.AttributeCount != right.AttributeCount || left.IsEmptyElement != right.IsEmptyElement )
                return false;
            var count = left.AttributeCount;
            for ( var i = 0; i < count; i ++ )
            {
                left.MoveToAttribute( i );
                right.MoveToAttribute( i );
                if ( left.Name != right.Name || left.NamespaceURI != right.NamespaceURI || left.Value != right.Value )
                    return false;
            }
            if ( count > 0 )
            {
                left.MoveToElement( );
                right.MoveToElement( );
            }
        }
        return ! right.Read( );
    }
}
