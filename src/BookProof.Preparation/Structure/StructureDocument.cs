using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.Preparation;

/// <summary>One spine content document as structure detection reads it: its book path and its XHTML source text.</summary>
public sealed record StructureSource( string Path, string Source );

/// <summary>A content document structure detection could not read, with the localized reason; it was not searched.</summary>
public sealed record StructureDocumentProblem( string Path, string Message );

/// <summary>
/// Where an element stands in its document. <see cref="ElementId"/> is the element's ID when it is a valid XML name used
/// once in the document; <see cref="ElementPath"/> always names the element by the local names and positions of it and
/// its ancestors, such as <c>/html/body[1]/div[2]/h1[1]</c>, where each position counts the preceding siblings of the
/// same local name and the document element has none. An ID never contains a slash, so <see cref="Fragment"/> cannot
/// confuse the two.
/// </summary>
public sealed record StructureAnchor( string Path, string? ElementId, string ElementPath )
{
    /// <summary>The ID when the element has a usable one, otherwise its element path.</summary>
    public string Fragment => ElementId ?? ElementPath;
}

/// <summary>
/// An element an expression selected: its anchor, its name as written in the source, the start of its text with runs of
/// whitespace read as one space, and the line, column and character offset of its start tag in the source that was read.
/// The column counts from 1 and names the opening angle bracket of the start tag.
/// </summary>
public sealed record StructureMatch( StructureAnchor Anchor, string Element, string Excerpt, int Line, int Column, int SourceOffset )
{
    /// <summary>The most characters of an element's text an excerpt shows; a longer text ends with an ellipsis.</summary>
    public const int ExcerptCharacters = 80;
}

/// <summary>
/// A content document parsed for structure detection and the owner of what describing its elements needs: the line
/// starts of its source, the IDs it uses exactly once and the element path steps of the children it has numbered, all
/// read on first use. The source is read as XML with DTDs ignored and no resolver, so no entity, DTD or other external
/// resource is ever loaded.
/// </summary>
internal sealed class StructureDocument
{
    private const string Ellipsis = "…";

    private readonly string _source;
    private int[]? _lineStarts;
    private HashSet<string>? _uniqueIds;

    // The path step of each element whose parent's children were numbered, by the position of its start tag, which no
    // other element of the document shares. Numbering a parent's children once keeps describing many siblings linear.
    private readonly Dictionary<( int Line, int Column ), string> _steps = [];

    private StructureDocument( string path, string source, XPathNavigator root )
    {
        Path = path;
        _source = source;
        Root = root;
    }

    internal string Path { get; }

    internal XPathNavigator Root { get; }

    /// <summary>The parsed document, or null after adding the localized reason to <paramref name="unreadable"/>.</summary>
    internal static StructureDocument? Read( StructureSource source, ICollection<StructureDocumentProblem> unreadable )
    {
        try
        {
            using var reader = SourceText.ReadXml( source.Source );
            return new( source.Path, source.Source, new XPathDocument( reader, XmlSpace.Preserve ).CreateNavigator() );
        }
        catch ( XmlException error )
        {
            unreadable.Add( new( source.Path, ErrorText.Format( PreparationText.XPathDocumentNotReadable, source.Path, error.LineNumber, error.LinePosition, FailureReason.Of( error ) ) ) );
            return null;
        }
    }

    internal StructureMatch Describe( XPathNavigator element )
    {
        var ( line, column ) = StartTag( element );

        // The column names the first character of the element name, one after its opening angle bracket.
        _lineStarts ??= SourceText.LineStarts( _source );
        var offset = _lineStarts[ line - 1 ] + column - 2;
        return new( new( Path, UniqueId( element ), ElementPath( element ) ), element.Name, Excerpt( element ), line, column - 1, offset );
    }

    private static ( int Line, int Column ) StartTag( XPathNavigator element )
    {
        // Only the navigators of an XPathDocument carry line information; the abstract navigator type does not declare it.
        object positioned = element;
        var location = ( IXmlLineInfo ) positioned;
        return ( location.LineNumber, location.LinePosition );
    }

    private string? UniqueId( XPathNavigator element )
    {
        _uniqueIds ??= UniqueIds();
        var id = element.GetAttribute( MarkupAttributes.Id, "" );
        return _uniqueIds.Contains( id ) ? id : null;
    }

    private HashSet<string> UniqueIds()
    {
        var uses = new Dictionary<string, int>( StringComparer.Ordinal );
        using var elements = Root.ReadSubtree();
        while ( elements.Read() )
        {
            if ( elements.NodeType != XmlNodeType.Element )
                continue;
            var id = elements.GetAttribute( MarkupAttributes.Id, "" );
            if ( id is not null && IsName( id ) )
            {
                uses[ id ] = uses.GetValueOrDefault( id ) + 1;
            }
        }

        return [ .. uses.Where( use => use.Value == 1 ).Select( use => use.Key ) ];
    }

    private static bool IsName( string id ) => id.Length > 0 && XmlConvert.IsStartNCNameChar( id[ 0 ] ) && id.All( XmlConvert.IsNCNameChar );

    private string ElementPath( XPathNavigator element )
    {
        var steps = new Stack<string>();
        for ( var cursor = element.Clone(); cursor.NodeType == XPathNodeType.Element; cursor.MoveToParent() )
        {
            steps.Push( Step( cursor ) );
        }

        return "/" + string.Join( '/', steps );
    }

    /// <summary>The element's local name and its position among the same-named children of its parent; the document element is the only one of its kind.</summary>
    private string Step( XPathNavigator element )
    {
        var start = StartTag( element );
        if ( _steps.TryGetValue( start, out var step ) )
            return step;

        var parent = element.Clone();
        parent.MoveToParent();
        if ( parent.NodeType == XPathNodeType.Root )
            return element.LocalName;

        NumberChildren( parent );
        return _steps[ start ];
    }

    private void NumberChildren( XPathNavigator parent )
    {
        var positions = new Dictionary<string, int>( StringComparer.Ordinal );
        var child = parent.Clone();
        if ( !child.MoveToFirstChild() )
            return;
        do
        {
            if ( child.NodeType != XPathNodeType.Element )
                continue;
            var position = positions[ child.LocalName ] = positions.GetValueOrDefault( child.LocalName ) + 1;
            _steps[ StartTag( child ) ] = string.Create( CultureInfo.InvariantCulture, $"{child.LocalName}[{position}]" );
        }
        while ( child.MoveToNext() );
    }

    /// <summary>The element's text up to <see cref="StructureMatch.ExcerptCharacters"/>, read only as far as the excerpt needs.</summary>
    private static string Excerpt( XPathNavigator element )
    {
        var text = new StringBuilder( StructureMatch.ExcerptCharacters + 1 );
        var pendingSpace = false;
        using var nodes = element.ReadSubtree();
        while ( text.Length <= StructureMatch.ExcerptCharacters && nodes.Read() )
        {
            if ( nodes.NodeType is not ( XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace ) )
                continue;
            foreach ( var character in nodes.Value )
            {
                if ( XmlConvert.IsWhitespaceChar( character ) )
                {
                    pendingSpace = text.Length > 0;
                    continue;
                }

                if ( pendingSpace )
                {
                    text.Append( ' ' );
                    pendingSpace = false;
                }

                text.Append( character );
                if ( text.Length > StructureMatch.ExcerptCharacters )
                    break;
            }
        }

        if ( text.Length <= StructureMatch.ExcerptCharacters )
            return text.ToString();

        // The cut keeps a surrogate pair whole.
        var cut = StructureMatch.ExcerptCharacters;
        if ( char.IsLowSurrogate( text[ cut ] ) && char.IsHighSurrogate( text[ cut - 1 ] ) )
        {
            cut --;
        }

        return text.ToString( 0, cut ) + Ellipsis;
    }
}
