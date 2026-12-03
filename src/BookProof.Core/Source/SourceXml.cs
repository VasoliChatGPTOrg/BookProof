using System.Xml;

namespace Vipl.BookProof.Core;

internal sealed record SourceAttribute( string Name, string Local, string Namespace, string Value, int Start, int End, int ValueStart, int ValueLength );

internal sealed record SourceElement( int Start,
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
    internal string? Language => Attribute( MarkupAttributes.Lang, "" );

    internal string? XmlLanguage => Attribute( MarkupAttributes.Lang, XmlNamespaces.Xml );

    internal string? Effective => Language ?? XmlLanguage ?? Inherited;

    internal string? Id => Attribute( MarkupAttributes.Id, "" );

    internal int AttributeCount => Attributes.Length;

    internal string? Types => Attribute( MarkupAttributes.Type, XmlNamespaces.Epub );

    internal string? Role => Attribute( MarkupAttributes.Role, "" );

    internal bool IsPageMarker => InBody && Namespace == XmlNamespaces.Xhtml && PageSemantics.IsMarker( Types, Role );

    internal bool IsNote => InBody && Namespace == XmlNamespaces.Xhtml && NoteSemantics.IsNote( Types, Role );

    internal bool IsNoteReference => InBody && Namespace == XmlNamespaces.Xhtml && NoteSemantics.IsReference( Types, Role );

    internal bool IsNoteBacklink => InBody && Namespace == XmlNamespaces.Xhtml && NoteSemantics.IsBacklink( Types, Role );

    internal bool IsSemanticReference => IsPageMarker || IsNoteReference || IsNoteBacklink;

    internal string? Attribute( string local, string ns ) => Attributes.FirstOrDefault( attribute => attribute.Local == local && attribute.Namespace == ns )?.Value;
}

internal static class SourceXml
{
    internal static SourceElement? At( IEnumerable<SourceElement> elements, int anchor, int active )
    {
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        return elements.Where( element => element.Start <= start && element.End >= end && ( active < element.End || anchor != active ) )
            .OrderBy( element => element.End - element.Start ).FirstOrDefault();
    }

    internal static IEnumerable<SourceElement> Read( string source, CancellationToken ct = default )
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
            }
            else if ( reader.NodeType == XmlNodeType.EndElement )
            {
                var start = Offset( reader, lines ) - 2;
                yield return stack.Pop() with
                {
                    CloseStart = start,
                    End = SourceFormatting.TagEnd( source, start )
                };
            }
        }
    }

    private static SourceElement ReadOpeningElement( string source, XmlReader reader, int[] lines, SourceElement? parent )
    {
        var start = Offset( reader, lines ) - 1;
        var end = SourceFormatting.TagEnd( source, start );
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
        return attributes.ToArray();
    }

    private static int Offset( XmlReader reader, int[] lines )
    {
        var location = ( IXmlLineInfo ) reader;
        return lines[ location.LineNumber - 1 ] + location.LinePosition - 1;
    }
}
