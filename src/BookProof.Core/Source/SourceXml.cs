using System.Xml;

namespace BookProof.Core;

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
    internal string? Language => Attribute( "lang", "" );

    internal string? XmlLanguage => Attribute( "lang", SourceXml.Xml );

    internal string? Effective => Language ?? XmlLanguage ?? Inherited;

    internal string? Id => Attribute( "id", "" );

    internal int AttributeCount => Attributes.Length;

    internal string? Attribute( string local, string ns ) => Attributes.FirstOrDefault( attribute => attribute.Local == local && attribute.Namespace == ns )?.Value;
}

internal static class SourceXml
{
    internal const string Xhtml = "http://www.w3.org/1999/xhtml", Xml = "http://www.w3.org/XML/1998/namespace";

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
        int Offset()
        {
            var location = ( IXmlLineInfo ) reader;
            return lines[ location.LineNumber - 1 ] + location.LinePosition - 1;
        }
        while ( reader.Read() )
        {
            ct.ThrowIfCancellationRequested();
            if ( reader.NodeType == XmlNodeType.Element )
            {
                var start = Offset() - 1;
                var end = SourceFormatting.TagEnd( source, start );
                var info = ( IXmlLineInfo ) reader;
                var line = info.LineNumber;
                var column = info.LinePosition - 1;
                var attributes = new List<SourceAttribute>();
                for ( var index = 0; index < reader.AttributeCount; index ++ )
                {
                    reader.MoveToAttribute( index );
                    var attributeStart = Offset();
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
                stack.TryPeek( out var parent );
                var element = new SourceElement( start,
                    start + 1,
                    reader.Name,
                    reader.LocalName,
                    reader.NamespaceURI,
                    end,
                    end,
                    end,
                    reader.IsEmptyElement,
                    parent?.InBody == true || parent is { Local: "body", Namespace: Xhtml },
                    reader.Depth,
                    line,
                    column,
                    attributes.ToArray(),
                    parent?.Effective );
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
                var start = Offset() - 2;
                yield return stack.Pop() with
                {
                    CloseStart = start,
                    End = SourceFormatting.TagEnd( source, start )
                };
            }
        }
    }
}
