using System.Runtime.ExceptionServices;
using System.Xml;
using System.Xml.XPath;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// A structure detection selector: an XPath 1.0 expression checked and compiled once, then evaluated against each XHTML
/// content document of a book. The prefixes <c>h</c> and <c>html</c> name the XHTML namespace, <c>epub</c> the EPUB
/// structural semantics vocabulary, <c>svg</c> SVG and <c>xlink</c> XLink. An unprefixed element name such as <c>h1</c>
/// names an XHTML element, as it does in a browser, while calibre's <c>//*[name()='h1']</c> keeps working because
/// <c>name()</c> compares the name as written. Empty text or <see cref="Off"/> selects nothing. An expression that is too
/// long, is not XPath 1.0, uses an undefined prefix, a variable or a function outside the core library and EXSLT
/// <c>re:test</c> (see <see cref="StructureXPathContext"/>), or computes a value instead of selecting nodes is refused
/// with a localized message that names it.
/// </summary>
public sealed class StructureXPath
{
    /// <summary>The longest expression read; a selector is a line of text, and a longer one is refused unread.</summary>
    public const int MaximumLength = 2_048;

    /// <summary>The prefix an unprefixed element name test receives; it names the XHTML namespace.</summary>
    public const string ElementPrefix = "h";

    /// <summary>The expression that turns a detection off, as in calibre's structure detection options.</summary>
    public const string Off = "/";

    /// <summary>The longest one evaluation of a selector may take in one content document (#453, #690).</summary>
    public const int MaximumEvaluationMilliseconds = 2_000;

    private static readonly ( string Prefix, string Uri )[] Bindings =
    [
        ( ElementPrefix, XmlNamespaces.Xhtml ), ( "html", XmlNamespaces.Xhtml ), ( "epub", XmlNamespaces.Epub ), ( "svg", XmlNamespaces.Svg ),
        ( "xlink", XmlNamespaces.Xlink )
    ];

    /// <summary>The prefixes an expression can use besides <c>xml</c>, in the order a refusal lists them.</summary>
    public static ImmutableArray<string> Prefixes { get; } = [ .. Bindings.Select( binding => binding.Prefix ) ];

    private readonly XPathExpression? _selector;

    private StructureXPath( string expression, string effective, XPathExpression? selector )
    {
        Expression = expression;
        Effective = effective;
        _selector = selector;
    }

    /// <summary>The expression as written.</summary>
    public string Expression { get; }

    /// <summary>The expression evaluated: each unprefixed element name test carries <see cref="ElementPrefix"/>.</summary>
    public string Effective { get; }

    /// <summary>Whether the expression is empty or <see cref="Off"/>, so that it selects nothing and reads no document.</summary>
    public bool IsOff => _selector is null;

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
            return new( expression, trimmed, null );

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

        var selector = Compile( scan.Qualified, expression, new StructureXPathContext( expression, Bindings ) );
        return selector.ReturnType == XPathResultType.NodeSet
            ? new( expression, scan.Qualified, selector )
            : throw new InvalidDataException( ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, expression ) );
    }

    /// <summary>
    /// The elements the expression selects in <paramref name="document"/>, in the order the evaluator yields them; the
    /// navigator moves on with the sequence, so a caller clones what it keeps.
    /// </summary>
    /// <exception cref="InvalidDataException">The expression selects text, an attribute or another node that is not an element, or its
    /// re:test pattern is refused.</exception>
    internal IEnumerable<XPathNavigator> SelectElements( XPathNavigator document )
    {
        // Only the checked node-set expression reaches the navigator. SelectFirst consumes the
        // same sequence without constructing another XPath expression from the user's text.
        if ( _selector is null )
        {
            yield break;
        }
        var selected = Refusing( () => document.Select( _selector ) );
        while ( Refusing( selected.MoveNext ) )
        {
            yield return Element( selected.Current is BoundedNavigator bounded ? bounded.Inner : selected.Current! );
        }
    }

    /// <summary>Runs one evaluation step, reporting a refusal or cancellation inside the evaluation (#690) as the evaluator's own.</summary>
    private static T Refusing<T>( Func<T> step )
    {
        try
        {
            return step();
        }
        catch ( XPathException failed ) when ( failed.InnerException is InvalidDataException or OperationCanceledException )
        {
            ExceptionDispatchInfo.Throw( failed.InnerException );
            throw;
        }
    }

    /// <summary>The first element in document order the expression selects in <paramref name="document"/>, or null.</summary>
    /// <exception cref="InvalidDataException">The first node selected is not an element.</exception>
    internal XPathNavigator? SelectFirst( XPathNavigator document ) => SelectElements( document ).FirstOrDefault()?.Clone();

    /// <summary>
    /// The elements the expression selects in a content document, within <see cref="MaximumEvaluationMilliseconds"/> and
    /// <paramref name="ct"/>; the navigators handed back are the document's own, so describing them is not charged.
    /// </summary>
    /// <exception cref="InvalidDataException">The expression is refused or runs past the time limit in this document.</exception>
    internal IEnumerable<XPathNavigator> SelectElements( StructureDocument document, CancellationToken ct ) =>
        SelectElements( new BoundedNavigator( document.Root, new( Expression, document.Path, ct ) ) );

    /// <summary>The first element in document order the expression selects in a content document, within the same bounds.</summary>
    internal XPathNavigator? SelectFirst( StructureDocument document, CancellationToken ct ) => SelectElements( document, ct ).FirstOrDefault()?.Clone();

    private XPathNavigator Element( XPathNavigator node ) => node.NodeType == XPathNodeType.Element ? node
        : throw new InvalidDataException( ErrorText.Format( PreparationText.XPathSelectsNonElements, Expression ) );

    private static XPathExpression Compile( string qualified, string expression, StructureXPathContext context )
    {
        try
        {
            return XPathExpression.Compile( qualified, context );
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
