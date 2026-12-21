namespace Vipl.BookProof.Preparation;

/// <summary>
/// The selectors of both kinds over one document, shared by HTML transform rules and element moves (#601); each reader is built
/// on first use and nothing is loaded.
/// </summary>
internal sealed class DocumentSelectors( TransformSource source )
{
    private DesignDocument? _model;
    private StructureDocument? _structure;

    /// <summary>The offsets of the start tags of the elements a rule selects, in document order.</summary>
    internal IEnumerable<int> Select( HtmlTransformRule rule ) => Select( rule.Selector );

    /// <summary>The offsets of the start tags of the elements a CSS selector or an XPath expression selects, in document order.</summary>
    internal IEnumerable<int> Select( string selector ) => ( UsesXPath( selector ) ? ByXPath( selector ) : BySelector( selector ) ).Distinct().Order();

    /// <summary>Whether a selector is an XPath expression rather than a CSS selector.</summary>
    internal static bool UsesXPath( string selector ) => selector.TrimStart() is [ '/' or '(', .. ];

    /// <summary>An element's name with its id and classes, as Structure shows elements.</summary>
    internal static string Label( SourceElement element )
    {
        var label = element.Name + ( element.Id is { Length: > 0 } id ? "#" + id : "" );
        return element.Attribute( MarkupAttributes.Class, "" ) is { } classes
            ? label + string.Concat( classes.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Select( name => "." + name ) )
            : label;
    }

    private IEnumerable<int> BySelector( string selector ) => ( _model ??= new( source.Source ) ).Document.QuerySelectorAll( selector )
        .Select( DesignDocument.SourceStart )
        .OfType<int>();

    private IEnumerable<int> ByXPath( string expression )
    {
        List<StructureDocumentProblem> unreadable = [];
        _structure ??= StructureDocument.Read( new( source.Path, source.Source ), unreadable ) ?? throw new InvalidDataException( unreadable[ 0 ].Message );
        return [ .. StructureXPath.Parse( expression ).SelectElements( _structure, CancellationToken.None ).Select( element => _structure.Describe( element ).SourceOffset ) ];
    }
}
