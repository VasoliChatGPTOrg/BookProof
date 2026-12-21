using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.XPath;
using System.Xml.Xsl;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// The namespaces and the one extension function a structure selector can use. Besides the XPath 1.0 core library it
/// resolves only EXSLT <c>re:test(text, pattern, flags?)</c>, which calibre's chapter and page break expressions use
/// (#453, #690). The flags are EXSLT's <c>g</c>, which a test ignores, and <c>i</c>, which ignores case. A pattern is
/// compiled once per expression, culture-invariant and bounded by <see cref="TransformPipeline.MatchTimeoutMilliseconds"/>
/// per match, so a backtracking pattern stops with a localized refusal instead of holding the document.
/// </summary>
internal sealed class StructureXPathContext : XsltContext
{
    /// <summary>The prefix bound to the EXSLT regular expression namespace, as calibre writes it.</summary>
    internal const string RegularExpressionPrefix = "re";

    /// <summary>The one extension function, by the qualified name an expression calls it with.</summary>
    internal const string TestFunction = RegularExpressionPrefix + ":" + TestName;

    /// <summary>The most distinct patterns one expression compiles; a selector states its patterns as literals.</summary>
    private const int MaximumPatterns = 64;

    private const string TestName = "test";

    private readonly RegularExpressionTest _test;

    internal StructureXPathContext( string expression, IEnumerable<( string Prefix, string Uri )> bindings ) : base( new NameTable() )
    {
        foreach ( var ( prefix, uri ) in bindings )
        {
            AddNamespace( prefix, uri );
        }

        AddNamespace( RegularExpressionPrefix, XmlNamespaces.ExsltRegularExpressions );
        _test = new( expression );
    }

    public override bool Whitespace => true;

    public override IXsltContextFunction ResolveFunction( string prefix, string name, XPathResultType[] ArgTypes ) =>
        name == TestName && LookupNamespace( prefix ) == XmlNamespaces.ExsltRegularExpressions ? _test
            : throw new InvalidOperationException( "Structure selectors are checked for extension functions before they are compiled." );

    public override IXsltContextVariable ResolveVariable( string prefix, string name ) =>
        throw new InvalidOperationException( "Structure selectors are checked for variables before they are compiled." );

    public override bool PreserveWhitespace( XPathNavigator node ) => true;

    public override int CompareDocument( string baseUri, string nextbaseUri ) => string.CompareOrdinal( baseUri, nextbaseUri );

    /// <summary>EXSLT <c>re:test</c>: whether the string value of its first argument contains a match of the pattern.</summary>
    private sealed class RegularExpressionTest( string expression ) : IXsltContextFunction
    {
        private readonly ConcurrentDictionary<( string Pattern, string Flags ), Regex> _patterns = new();

        public int Minargs => 2;

        public int Maxargs => 3;

        public XPathResultType ReturnType => XPathResultType.Boolean;

        public XPathResultType[] ArgTypes { get; } = [ XPathResultType.String, XPathResultType.String, XPathResultType.String ];

        public object Invoke( XsltContext xsltContext, object[] args, XPathNavigator docContext )
        {
            var pattern = Pattern( Text( args[ 1 ] ), args.Length > 2 ? Text( args[ 2 ] ) : "" );
            try
            {
                return pattern.IsMatch( Text( args[ 0 ] ) );
            }
            catch ( RegexMatchTimeoutException )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.XPathPatternTimedOut, expression, pattern.ToString(), TransformPipeline.MatchTimeoutMilliseconds ) );
            }
        }

        private Regex Pattern( string pattern, string flags )
        {
            if ( _patterns.TryGetValue( ( pattern, flags ), out var compiled ) )
                return compiled;
            if ( _patterns.Count == MaximumPatterns )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.XPathPatternLimitReached, expression, MaximumPatterns ) );
            }

            try
            {
                compiled = new( pattern, Options( pattern, flags ), TimeSpan.FromMilliseconds( TransformPipeline.MatchTimeoutMilliseconds ) );
            }
            catch ( ArgumentException )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.XPathPatternNotValid, expression, pattern, flags ) );
            }

            return _patterns.GetOrAdd( ( pattern, flags ), compiled );
        }

        private RegexOptions Options( string pattern, string flags )
        {
            var options = RegexOptions.CultureInvariant;
            foreach ( var flag in flags )
            {
                options |= flag switch
                {
                    'i' => RegexOptions.IgnoreCase,
                    'g' => RegexOptions.None,
                    _ => throw new InvalidDataException( ErrorText.Format( PreparationText.XPathPatternNotValid, expression, pattern, flags ) )
                };
            }

            return options;
        }

        /// <summary>The XPath string value of an argument: the first node of a node set, a number or truth value in XPath form.</summary>
        private static string Text( object argument ) => argument switch
        {
            string text => text,
            XPathNodeIterator nodes => nodes.MoveNext() ? nodes.Current!.Value : "",
            XPathNavigator node => node.Value,
            bool truth => truth ? "true" : "false",
            double number => number.ToString( CultureInfo.InvariantCulture ),
            _ => Convert.ToString( argument, CultureInfo.InvariantCulture ) ?? ""
        };
    }
}
