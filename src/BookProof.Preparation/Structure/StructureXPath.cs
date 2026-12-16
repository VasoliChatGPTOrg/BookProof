using System.Xml;
using System.Xml.XPath;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// A structure detection selector: an XPath 1.0 expression checked and compiled once, then evaluated against each XHTML
/// content document of a book. The prefixes <c>h</c> and <c>html</c> name the XHTML namespace, <c>epub</c> the EPUB
/// structural semantics vocabulary, <c>svg</c> SVG and <c>xlink</c> XLink. An unprefixed element name such as <c>h1</c>
/// names an XHTML element, as it does in a browser, while calibre's <c>//*[name()='h1']</c> keeps working because
/// <c>name()</c> compares the name as written. Empty text or <see cref="Off"/> selects nothing. An expression that is too
/// long, is not XPath 1.0, uses an undefined prefix, a variable or a function outside the core library, or computes a
/// value instead of selecting nodes is refused with a localized message that names it.
/// </summary>
public sealed class StructureXPath
{
    /// <summary>The longest expression read; a selector is a line of text, and a longer one is refused unread.</summary>
    public const int MaximumLength = 2_048;

    /// <summary>The prefix an unprefixed element name test receives; it names the XHTML namespace.</summary>
    public const string ElementPrefix = "h";

    /// <summary>The expression that turns a detection off, as in calibre's structure detection options.</summary>
    public const string Off = "/";

    private static readonly ( string Prefix, string Uri )[] Bindings =
    [
        ( ElementPrefix, XmlNamespaces.Xhtml ), ( "html", XmlNamespaces.Xhtml ), ( "epub", XmlNamespaces.Epub ), ( "svg", XmlNamespaces.Svg ),
        ( "xlink", XmlNamespaces.Xlink )
    ];

    /// <summary>The prefixes an expression can use besides <c>xml</c>, in the order a refusal lists them.</summary>
    public static ImmutableArray<string> Prefixes { get; } = [ .. Bindings.Select( binding => binding.Prefix ) ];

    // Each evaluation runs a clone, so one selector can serve several documents and threads.
    private readonly XPathExpression? _all, _first;

    private StructureXPath( string expression, string effective, XPathExpression? all, XPathExpression? first )
    {
        Expression = expression;
        Effective = effective;
        _all = all;
        _first = first;
    }

    /// <summary>The expression as written.</summary>
    public string Expression { get; }

    /// <summary>The expression evaluated: each unprefixed element name test carries <see cref="ElementPrefix"/>.</summary>
    public string Effective { get; }

    /// <summary>Whether the expression is empty or <see cref="Off"/>, so that it selects nothing and reads no document.</summary>
    public bool IsOff => _all is null;

    /// <summary>Checks and compiles <paramref name="expression"/>.</summary>
    /// <exception cref="InvalidDataException">The expression cannot select elements; the message names it.</exception>
    public static StructureXPath Parse( string expression )
    {
        ArgumentNullException.ThrowIfNull( expression );
        if ( expression.Length > MaximumLength )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.XPathExpressionTooLong, MaximumLength ) );
        }

        var trimmed = expression.Trim();
        if ( trimmed.Length == 0 || trimmed == Off )
            return new( expression, trimmed, null, null );

        var namespaces = Namespaces();
        var scan = XPathNameScanner.Qualify( expression, ElementPrefix, namespaces );
        var refusal = scan.Problem switch
        {
            XPathNameProblem.UndefinedPrefix => ErrorText.Format( PreparationText.XPathPrefixNotDefined, expression, scan.Name, string.Join( ", ", Prefixes ) ),
            XPathNameProblem.UnsupportedFunction => ErrorText.Format( PreparationText.XPathFunctionNotSupported, expression, scan.Name ),
            XPathNameProblem.Variable => ErrorText.Format( PreparationText.XPathVariablesNotSupported, expression, scan.Name ),
            _ => null
        };
        if ( refusal is not null )
        {
            throw new InvalidDataException( refusal );
        }

        var all = Compile( scan.Qualified, expression, namespaces );
        return all.ReturnType == XPathResultType.NodeSet
            ? new( expression, scan.Qualified, all, Compile( "(" + scan.Qualified + ")[1]", expression, namespaces ) )
            : throw new InvalidDataException( ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, expression ) );
    }

    /// <summary>
    /// The elements the expression selects in <paramref name="document"/>, in the order the evaluator yields them; the
    /// navigator moves on with the sequence, so a caller clones what it keeps.
    /// </summary>
    /// <exception cref="InvalidDataException">The expression selects text, an attribute or another node that is not an element.</exception>
    internal IEnumerable<XPathNavigator> SelectElements( XPathNavigator document )
    {
        var selected = Nodes( document, _all );
        while ( selected.MoveNext() )
        {
            yield return Element( selected.Current! );
        }
    }

    /// <summary>The first element in document order the expression selects in <paramref name="document"/>, or null.</summary>
    /// <exception cref="InvalidDataException">The first node selected is not an element.</exception>
    internal XPathNavigator? SelectFirst( XPathNavigator document )
    {
        var selected = Nodes( document, _first );
        return selected.MoveNext() ? Element( selected.Current! ).Clone() : null;
    }

    private XPathNavigator Element( XPathNavigator node ) => node.NodeType == XPathNodeType.Element ? node
        : throw new InvalidDataException( ErrorText.Format( PreparationText.XPathSelectsNonElements, Expression ) );

    // Parse has verified that these compiled expressions return node sets. Book text is only read as data.
    private static XPathNodeIterator Nodes( XPathNavigator document, XPathExpression? selector )
    {
        if ( selector is null )
        {
            throw new InvalidOperationException( "A selector that is off selects nothing." );
        }

        return ( XPathNodeIterator ) document.Evaluate( selector.Clone() );
    }

    private static XPathExpression Compile( string qualified, string expression, IXmlNamespaceResolver namespaces )
    {
        try
        {
            return XPathExpression.Compile( qualified, namespaces );
        }
        catch ( XPathException error )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.XPathExpressionNotValid, expression ), error );
        }
    }

    private static XmlNamespaceManager Namespaces()
    {
        var namespaces = new XmlNamespaceManager( new NameTable() );
        foreach ( var ( prefix, uri ) in Bindings )
        {
            namespaces.AddNamespace( prefix, uri );
        }

        return namespaces;
    }
}
