using System.Xml;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed record SourceAttribute( string Name, string Local, string Namespace, string Value, int Start, int End, int ValueStart, int ValueLength );

public sealed record SourceElement( int Start,
    int NameStart,
    string Name,
    string Local,
    string Namespace,
    int OpenEnd,
    int CloseStart,
    int End,
    bool Empty,
    bool InBody,
    int Depth,
    int Line,
    int Column,
    SourceAttribute[] Attributes,
    string? Inherited )
{
    public string? Language => Attribute( MarkupAttributes.Lang, "" );

    public string? XmlLanguage => Attribute( MarkupAttributes.Lang, XmlNamespaces.Xml );

    public string? Effective => Language ?? XmlLanguage ?? Inherited;

    public string? Id => Attribute( MarkupAttributes.Id, "" );

    public int AttributeCount => Attributes.Length;

    public string? Types => Attribute( MarkupAttributes.Type, XmlNamespaces.Epub );

    public string? Role => Attribute( MarkupAttributes.Role, "" );

    public bool IsPageMarker => InBody && Namespace == XmlNamespaces.Xhtml && PageSemantics.IsMarker( Types, Role );

    public bool IsNote => InBody && Namespace == XmlNamespaces.Xhtml && NoteSemantics.IsNote( Types, Role );

    public bool IsNoteReference => InBody && Namespace == XmlNamespaces.Xhtml && NoteSemantics.IsReference( Types, Role );

    public bool IsNoteBacklink => InBody && Namespace == XmlNamespaces.Xhtml && NoteSemantics.IsBacklink( Types, Role );

    public bool IsSemanticReference => IsPageMarker || IsNoteReference || IsNoteBacklink;

    public string? Attribute( string local, string ns ) => Attributes.FirstOrDefault( attribute => attribute.Local == local && attribute.Namespace == ns )?.Value;
}

public static class SourceXml
{
    private static int MarkerEnd( string source, int start, string opening, string closing ) => source.IndexOf( closing, start + opening.Length, StringComparison.Ordinal ) + closing.Length;

    public static int TagEnd( string source, int start )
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
            switch ( c )
            {
                case '\'' or '"':
                    quote = c;
                    continue;
                case '[':
                    brackets ++;
                    break;
                case ']':
                    brackets --;
                    break;
                case '>' when brackets == 0:
                    return i + 1;
            }
        }
        throw new InvalidDataException( BookModelErrors.AnXMLTagIsIncomplete );
    }

    public static SourceElement? At( IEnumerable<SourceElement> elements, int anchor, int active )
    {
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        return elements.Where( element => element.Start <= start && element.End >= end && ( active < element.End || anchor != active ) )
            .OrderBy( element => element.End - element.Start ).FirstOrDefault();
    }

    /// <summary>The elements of a source that may be of another kind; none when it is not well-formed XML.</summary>
    public static SourceElement[] ReadWellFormed( string source, CancellationToken ct = default )
    {
        try
        {
            return [ .. Read( source, ct ) ];
        }
        catch ( XmlException )
        {
            return [];
        }
    }

    public static IEnumerable<SourceElement> Read( string source, CancellationToken ct = default )
    {
        var lines = SourceText.LineStarts( source, ct );
        using var reader = SourceText.ReadXml( source );
        var stack = new Stack<SourceElement>();
        while ( reader.Read() )
        {
            ct.ThrowIfCancellationRequested();
            if ( reader.NodeType == XmlNodeType.Element )
            {
                stack.TryPeek( out var parent );
                var element = ReadOpeningElement( source, reader, lines, parent );
                if ( element.Empty )
                {
                    yield return element;
                }
                else
                {
                    stack.Push( element );
                }
                continue;
            }
            if ( reader.NodeType != XmlNodeType.EndElement )
                continue;
            var start = Offset( reader, lines ) - 2;
            yield return stack.Pop() with
            {
                CloseStart = start,
                End = TagEnd( source, start )
            };
        }
    }

    private static SourceElement ReadOpeningElement( string source, XmlReader reader, int[] lines, SourceElement? parent )
    {
        var start = Offset( reader, lines ) - 1;
        var end = TagEnd( source, start );
        var info = ( IXmlLineInfo ) reader;
        var line = info.LineNumber;
        var column = info.LinePosition - 1;
        var attributes = ReadAttributes( source, reader, lines );
        return new( start,
            start + 1,
            reader.Name,
            reader.LocalName,
            reader.NamespaceURI,
            end,
            end,
            end,
            reader.IsEmptyElement,
            parent?.InBody == true || parent is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml },
            reader.Depth,
            line,
            column,
            attributes,
            parent?.Effective );
    }

    private static SourceAttribute[] ReadAttributes( string source, XmlReader reader, int[] lines )
    {
        var attributes = new List<SourceAttribute>();
        for ( var index = 0; index < reader.AttributeCount; index ++ )
        {
            reader.MoveToAttribute( index );
            var attributeStart = Offset( reader, lines );
            var valueStart = source.IndexOf( '=', attributeStart ) + 1;
            while ( char.IsWhiteSpace( source[ valueStart ] ) )
            {
                valueStart ++;
            }

            var quote = source[ valueStart ++ ];
            var valueEnd = source.IndexOf( quote, valueStart );
            attributes.Add( new( reader.Name, reader.LocalName, reader.NamespaceURI, reader.Value, attributeStart, valueEnd + 1, valueStart, valueEnd - valueStart ) );
        }
        reader.MoveToElement();
        return [ .. attributes ];
    }

    private static int Offset( XmlReader reader, int[] lines )
    {
        var location = ( IXmlLineInfo ) reader;
        return lines[ location.LineNumber - 1 ] + location.LinePosition - 1;
    }
}
