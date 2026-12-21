using System.Collections.Frozen;
using System.Text;
using System.Xml;

namespace Vipl.BookProof.Preparation;

/// <summary>What a name in an XPath expression asks for that structure detection cannot evaluate.</summary>
internal enum XPathNameProblem
{
    None,

    /// <summary>The expression is not made of XPath 1.0 tokens; the compiler reports it.</summary>
    NotTokens,

    UndefinedPrefix,
    UnsupportedFunction,
    Variable
}

/// <summary>The expression with its unprefixed element name tests qualified, or the name that stops it.</summary>
internal readonly record struct XPathNameScan( string Qualified, XPathNameProblem Problem = XPathNameProblem.None, string Name = "" );

/// <summary>
/// Reads an XPath 1.0 expression as the tokens section 3.7 of the XPath 1.0 recommendation defines, so that an
/// unprefixed element name test selects XHTML elements. A content document puts every element in the XHTML namespace,
/// where a plain XPath 1.0 name test such as <c>//h1</c> finds nothing. The HTML standard makes the XHTML namespace the
/// default element namespace of an expression evaluated against an HTML document, and the scanner applies the same rule
/// by giving such a name test the element prefix. Attribute and namespace name tests, prefixed names, wildcards,
/// function names, node types, operators, literals and numbers stay as written.
/// </summary>
internal static class XPathNameScanner
{
    private const string AttributeAxis = "attribute", NamespaceAxis = "namespace";

    /// <summary>The XPath 1.0 core function library and EXSLT <c>re:test</c>, the one extension function calibre selectors use (#690).</summary>
    private static readonly FrozenSet<string> CoreFunctions = new[]
    {
        "last",
        "position",
        "count",
        "id",
        "local-name",
        "namespace-uri",
        "name",
        "string",
        "concat",
        "starts-with",
        "contains",
        "substring-before",
        "substring-after",
        "substring",
        "string-length",
        "normalize-space",
        "translate",
        "boolean",
        "not",
        "true",
        "false",
        "lang",
        "number",
        "sum",
        "floor",
        "ceiling",
        "round",
        StructureXPathContext.TestFunction
    }.ToFrozenSet( StringComparer.Ordinal );

    private static readonly FrozenSet<string> NodeTypes = new[] { "comment", "text", "processing-instruction", "node" }.ToFrozenSet( StringComparer.Ordinal );

    private enum TokenKind
    {
        /// <summary>A character that starts no XPath 1.0 token.</summary>
        Invalid,

        /// <summary><c>(</c>, <c>[</c>, <c>,</c>, <c>@</c> or <c>::</c>: a name after it is a name test.</summary>
        Opening,

        /// <summary><c>)</c>, <c>]</c>, <c>.</c> or <c>..</c>: a name after it is an operator.</summary>
        Closing,

        Operator,
        Literal,
        Number,
        Variable,
        NameTest,
        NodeType,
        FunctionName,
        AxisName
    }

    /// <summary>One token of the expression; a prefixed name keeps its prefix apart.</summary>
    private readonly record struct Token( TokenKind Kind, int Start, int Length, string? Prefix = null )
    {
        internal int End => Start + Length;
    }

    /// <summary>
    /// Qualifies <paramref name="expression"/> with <paramref name="elementPrefix"/>, or names the first prefix
    /// <paramref name="namespaces"/> does not define, the first function outside the core library or the first variable.
    /// </summary>
    internal static XPathNameScan Qualify( string expression, string elementPrefix, IXmlNamespaceResolver namespaces )
    {
        var qualified = new StringBuilder( expression.Length + elementPrefix.Length + 1 );
        var copied = 0;
        var elementAxis = true;
        foreach ( var token in Tokens( expression ) )
        {
            var text = expression[ token.Start .. token.End ];
            switch ( token.Kind )
            {
                case TokenKind.Invalid:
                    return new( expression, XPathNameProblem.NotTokens );
                case TokenKind.Variable:
                    return new( expression, XPathNameProblem.Variable, text );
                case TokenKind.FunctionName when !CoreFunctions.Contains( text ):
                    return new( expression, XPathNameProblem.UnsupportedFunction, text );
                case TokenKind.NameTest when token.Prefix is { } prefix && namespaces.LookupNamespace( prefix ) is null:
                    return new( expression, XPathNameProblem.UndefinedPrefix, prefix );
                case TokenKind.NameTest when token.Prefix is null && text != "*" && elementAxis:
                    qualified.Append( expression, copied, token.Start - copied ).Append( elementPrefix ).Append( ':' );
                    copied = token.Start;
                    break;
                case TokenKind.Opening:
                case TokenKind.Closing:
                case TokenKind.Operator:
                case TokenKind.Literal:
                case TokenKind.Number:
                case TokenKind.NameTest:
                case TokenKind.NodeType:
                case TokenKind.FunctionName:
                case TokenKind.AxisName:
                default:
                    break;
            }

            elementAxis = token.Kind switch
            {
                TokenKind.AxisName => text is not ( AttributeAxis or NamespaceAxis ),
                TokenKind.Opening when text == "@" => false,
                TokenKind.Opening when text == "::" => elementAxis,
                _ => true
            };
        }

        return new( qualified.Append( expression, copied, expression.Length - copied ).ToString() );
    }

    /// <summary>The tokens of <paramref name="expression"/> without whitespace; an invalid token ends the sequence.</summary>
    private static IEnumerable<Token> Tokens( string expression )
    {
        // At the start, and after one of @ :: ( [ , or an operator, a name is a name test and * a wildcard.
        var operand = true;
        var index = 0;
        while ( index < expression.Length )
        {
            if ( XmlConvert.IsWhitespaceChar( expression[ index ] ) )
            {
                index ++;
                continue;
            }

            var token = Next( expression, index, operand );
            yield return token;
            if ( token.Kind == TokenKind.Invalid )
            {
                yield break;
            }
            operand = token.Kind is TokenKind.Opening or TokenKind.Operator;
            index = token.End;
        }
    }

    private static Token Next( string expression, int index, bool operand )
    {
        var character = expression[ index ];
        var following = At( expression, index + 1 );
        switch ( character )
        {
            case '(' or '[' or ',' or '@':
                return new( TokenKind.Opening, index, 1 );
            case ':' when following == ':':
                return new( TokenKind.Opening, index, 2 );
            case ')' or ']':
                return new( TokenKind.Closing, index, 1 );
            case '.' when following == '.':
                return new( TokenKind.Closing, index, 2 );
            case '.' when !char.IsAsciiDigit( following ):
                return new( TokenKind.Closing, index, 1 );
            case '/' when following == '/':
            case '!' or '<' or '>' when following == '=':
                return new( TokenKind.Operator, index, 2 );
            case '/' or '|' or '+' or '-' or '=' or '<' or '>':
                return new( TokenKind.Operator, index, 1 );
            case '*':
                return new( operand ? TokenKind.NameTest : TokenKind.Operator, index, 1 );
            case '\'' or '"':
                var close = expression.IndexOf( character, index + 1 );
                return close < 0 ? new( TokenKind.Invalid, index, 1 ) : new( TokenKind.Literal, index, close + 1 - index );
            case '$':
                var variable = Name( expression, index + 1, true );
                return variable.Kind == TokenKind.Invalid ? variable : new( TokenKind.Variable, index, variable.End - index );
        }

        if ( char.IsAsciiDigit( character ) || character == '.' )
            return new( TokenKind.Number, index, NumberEnd( expression, index ) - index );
        return Name( expression, index, operand );
    }

    /// <summary>A name: an operator name after an operand, otherwise a node type, function, axis or name test by what follows it.</summary>
    private static Token Name( string expression, int start, bool operand )
    {
        if ( !XmlConvert.IsStartNCNameChar( At( expression, start ) ) )
            return new( TokenKind.Invalid, start, 1 );

        var end = NameEnd( expression, start );
        if ( !operand )
            return new( TokenKind.Operator, start, end - start );

        string? prefix = null;
        if ( At( expression, end ) == ':' && At( expression, end + 1 ) != ':' )
        {
            prefix = expression[ start .. end ];
            if ( At( expression, end + 1 ) == '*' )
                return new( TokenKind.NameTest, start, end + 2 - start, prefix );
            if ( !XmlConvert.IsStartNCNameChar( At( expression, end + 1 ) ) )
                return new( TokenKind.Invalid, start, end + 1 - start );
            end = NameEnd( expression, end + 1 );
        }

        var next = end;
        while ( XmlConvert.IsWhitespaceChar( At( expression, next ) ) )
        {
            next ++;
        }

        if ( At( expression, next ) == '(' )
            return new( prefix is null && NodeTypes.Contains( expression[ start .. end ] ) ? TokenKind.NodeType : TokenKind.FunctionName, start, end - start, prefix );
        if ( prefix is null && At( expression, next ) == ':' && At( expression, next + 1 ) == ':' )
            return new( TokenKind.AxisName, start, end - start );
        return new( TokenKind.NameTest, start, end - start, prefix );
    }

    private static int NameEnd( string expression, int index )
    {
        while ( index < expression.Length && XmlConvert.IsNCNameChar( expression[ index ] ) )
        {
            index ++;
        }

        return index;
    }

    /// <summary>The end of <c>Digits ('.' Digits?)?</c> or <c>'.' Digits</c>.</summary>
    private static int NumberEnd( string expression, int index )
    {
        while ( char.IsAsciiDigit( At( expression, index ) ) )
        {
            index ++;
        }

        if ( At( expression, index ) != '.' )
            return index;
        index ++;
        while ( char.IsAsciiDigit( At( expression, index ) ) )
        {
            index ++;
        }

        return index;
    }

    private static char At( string expression, int index ) => index < expression.Length ? expression[ index ] : '\0';
}
