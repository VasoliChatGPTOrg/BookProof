namespace Vipl.BookProof.EpubStructure;

/// <summary>A body element of a source: its span, name, ID, classes and depth below body, which is depth zero.</summary>
public sealed record DomNode( int Start, int End, string Name, string? Id, string? Classes, int Depth )
{
    /// <summary>The element as a style rule would select it, such as <c>h2#intro.title</c>.</summary>
    public string Label
    {
        get
        {
            var label = Id is { Length: > 0 } ? Name + "#" + Id : Name;
            return Classes?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) is { Length: > 0 } classes ? label + "." + string.Join( ".", classes ) : label;
        }
    }

    internal static DomNode Of( SourceElement element, int depth ) => new( element.Start, element.End, element.Name, element.Id, element.Attribute( MarkupAttributes.Class, "" ), depth );

    public bool Contains( DomNode other ) => Start < other.Start && other.End <= End;
}

/// <summary>The element structure of a document's body, for the Structure breadcrumb and DOM tree.</summary>
public static class DomOutline
{
    /// <summary>The body and its descendant elements in document order.</summary>
    public static ImmutableArray<DomNode> Read( string source, CancellationToken ct = default )
    {
        var elements = SourceXml.Read( source, ct ).ToArray();
        var body = elements.FirstOrDefault( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } );
        if ( body is null )
            return [];
        return [ .. elements
            .Where( element => element == body || element.InBody && element.Start > body.Start && element.End <= body.End )
            .OrderBy( element => element.Start )
            .Select( element => DomNode.Of( element, element.Depth - body.Depth ) ) ];
    }

    /// <summary>The elements from body down to the innermost element that starts at or contains <paramref name="offset"/>.</summary>
    public static ImmutableArray<DomNode> Breadcrumb( ImmutableArray<DomNode> nodes, int offset ) => [ .. nodes.Where( node => node.Start <= offset && offset < node.End ) ];

    /// <summary>The direct children of <paramref name="parent"/>.</summary>
    public static IEnumerable<DomNode> Children( ImmutableArray<DomNode> nodes, DomNode parent ) => nodes.Where( node => node.Depth == parent.Depth + 1 && parent.Contains( node ) );
}
