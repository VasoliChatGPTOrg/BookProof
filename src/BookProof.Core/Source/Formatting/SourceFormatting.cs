using System.Text;

namespace Vipl.BookProof.Core;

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

                var next = edit.Tokens.FirstOrDefault( t => t.Before >= relative );
                return edit.Start + delta + ( next?.After ?? edit.After.Length );
            }
            delta += edit.After.Length - edit.Before.Length;
        }
        return Math.Clamp( offset + delta, 0, Text.Length );
    }
}

/// <summary>Format tag attributes only. Text, mixed-content whitespace and opaque XML sections stay exact.</summary>
public static partial class SourceFormatting
{
    private const int MaximumIndentDepth = 24;
    private const int AttributeIndentSize = 2;

    public static FormattedSource FormatXhtml( string source ) => FormatXhtml( source, 0, source.Length, CancellationToken.None );

    public static SourceCleanupPreview PreviewXhtml( string source, int start, int end, CancellationToken ct = default )
    {
        var formatted = FormatXhtml( source, start, end, ct );
        return new( source,
            formatted.Text,
            formatted.Edits.Select( edit => new SourceCleanupChange( edit.Start, edit.Before.Length,
                edit.Before, edit.After, ErrorText.SourceTagAttributesFormatted ) ).ToArray() );
    }

    private static FormattedSource FormatXhtml( string source, int start, int end, CancellationToken ct, SourceLineFormat? options = null )
    {
        SourceStructure.CheckRange( source, start, end, ct );
        var eol = source.Contains( "\r\n", StringComparison.Ordinal ) ? "\r\n" : "\n";
        var edits = new List<SourceFormatEdit>();
        foreach ( var element in SourceXml.Read( source, ct ).Where( element => element.Start >= start && element.OpenEnd <= end ).OrderBy( element => element.Start ) )
        {
            var original = source[ element.Start .. element.OpenEnd ];
            var edit = FormatOpeningTag( source, element, original, eol, options );
            if ( original != edit.After )
            {
                edits.Add( edit );
            }
        }

        var result = SourceText.ApplyEdits( source, edits.Select( edit => ( edit.Start, edit.Before.Length, edit.After ) ), ct );
        if ( !Equivalent( source, result ) )
        {
            throw new InvalidDataException( ErrorText.FormattingWouldChangeXMLContentSourceWasRetained );
        }

        return new( result, edits.AsReadOnly() );
    }

    private static SourceFormatEdit FormatOpeningTag( string source, SourceElement element, string original, string eol, SourceLineFormat? options )
    {
        var nameEnd = element.Name.Length + 1;
        var tail = element.Empty ? "/>" : ">";
        var formatted = new StringBuilder( original[ .. nameEnd ] );
        var tokens = new List<SourceFormatToken> { new( 0, 0, nameEnd ) };
        var separator = element.Attributes.Length > 1
            ? eol + LineIndent( element.Depth + 1, options ?? new( Indentation: AttributeIndentSize ) ) : " ";
        foreach ( var attribute in element.Attributes )
        {
            formatted.Append( separator );
            var length = attribute.End - attribute.Start;
            tokens.Add( new( attribute.Start - element.Start, formatted.Length, length ) );
            formatted.Append( source.AsSpan( attribute.Start, length ) );
        }

        tokens.Add( new( original.Length - tail.Length, formatted.Length, tail.Length ) );
        return new( element.Start, original, formatted.Append( tail ).ToString(), tokens.AsReadOnly() );
    }

    /// <summary>Returns the offset after the closing marker, or the closing length minus one when it is missing.</summary>
    private static int MarkerEnd( string source, int start, string opening, string closing ) => source.IndexOf( closing, start + opening.Length, StringComparison.Ordinal ) + closing.Length;

    internal static int TagEnd( string source, int start )
    {
        if ( source.AsSpan( start ).StartsWith( XmlSyntax.CommentStart ) )
            return MarkerEnd( source, start, XmlSyntax.CommentStart, XmlSyntax.CommentEnd );
        if ( source.AsSpan( start ).StartsWith( XmlSyntax.CDataStart ) )
            return MarkerEnd( source, start, XmlSyntax.CDataStart, XmlSyntax.CDataEnd );
        if ( source.AsSpan( start ).StartsWith( XmlSyntax.ProcessingInstructionStart ) )
            return MarkerEnd( source, start, XmlSyntax.ProcessingInstructionStart, XmlSyntax.ProcessingInstructionEnd );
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
            if ( source.AsSpan( i ).StartsWith( XmlSyntax.CommentStart ) )
            {
                i = MarkerEnd( source, i, XmlSyntax.CommentStart, XmlSyntax.CommentEnd ) - 1;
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
        throw new InvalidDataException( ErrorText.AnXMLTagIsIncomplete );
    }

    private static bool Equivalent( string before, string after, bool collapsedWhitespace = false )
    {
        using var left = SourceText.ReadXml( before );
        using var right = SourceText.ReadXml( after );
        while ( ReadEvent( left ) )
        {
            if ( !ReadEvent( right ) || left.NodeType != right.NodeType || left.Name != right.Name || left.NamespaceURI != right.NamespaceURI || !EqualValue() || left.AttributeCount != right.AttributeCount || left.IsEmptyElement != right.IsEmptyElement )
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
                left.MoveToElement();
                right.MoveToElement();
            }
        }
        return !ReadEvent( right );

        bool ReadEvent( System.Xml.XmlReader reader )
        {
            while ( reader.Read() )
            {
                if ( !collapsedWhitespace || reader.NodeType != System.Xml.XmlNodeType.Whitespace )
                    return true;
            }
            return false;
        }

        bool EqualValue() => left.Value == right.Value || collapsedWhitespace && left.NodeType == System.Xml.XmlNodeType.Text &&
            CollapseHtmlSpaces( left.Value ) == CollapseHtmlSpaces( right.Value );
    }
}
