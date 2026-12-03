using System.Xml.Linq;

namespace Vipl.BookProof.App.Editing;

/// <summary>Extends AvaloniaEdit's bundled grammars while keeping line-based highlighting and span state.</summary>
internal static class EmbeddedSourceSyntax
{
    private static readonly XNamespace Xshd = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";
    private const string Identifier = @"[-\p{L}_][-\p{L}\p{N}_]*";
    private const string Dimension = @"(?<![-\w.])[+-]?(?:\d*\.\d+|\d+)(?:%|[a-zA-Z]+)(?![-\w])";
    private const string Function = Identifier + @"(?=\()";
    private const string StyleOpening = @"<(?:" + Identifier + @":)?style(?=[\s/>]|$)";

    private const string StyleClosing = @"</(?:" + Identifier + @":)?style(?=[\s>]|$)";
    private const string StyleBoundary = "(?=" + StyleClosing + "|]]>)";

    internal static void ExtendXml( XElement xml, XElement? css )
    {
        AddColors( xml, "Namespace", "Text" );
        var xmlRules = xml.Element( Xshd + "RuleSet" )!;
        var tag = xmlRules.Elements( Xshd + "Span" ).Single( span => ( string? ) span.Attribute( "color" ) == "XmlTag" );
        var tagRules = tag.Element( Xshd + "RuleSet" )!;
        var names = tagRules.Elements( Xshd + "Rule" ).First();
        names.Value = Identifier + @"(?=\s*=)";
        names.AddBeforeSelf( Rule( "Namespace", Identifier + @"(?=:" + Identifier + ")" ) );
        if ( css is null )
            return;

        ExtendCss( css );
        foreach ( var span in css.Descendants( Xshd + "Span" ) )
        {
            // Recover the surrounding markup even when a CSS block, comment or string is incomplete.
            if ( span.Element( Xshd + "End" ) is { } end )
            {
                end.Value = "(?:" + end.Value + ")|" + StyleBoundary;
            }
            else if ( span.Attribute( "end" ) is { } endAttribute )
            {
                endAttribute.Value = "(?:" + endAttribute.Value + ")|" + StyleBoundary;
            }
        }
        var namesInXml = xml.Elements( Xshd + "Color" ).Select( color => ( string? ) color.Attribute( "name" ) ).ToHashSet();
        xml.AddFirst( css.Elements( Xshd + "Color" ).Where( color => !namesInXml.Contains( ( string? ) color.Attribute( "name" ) ) ) );

        var stylesheet = new XElement( css.Element( Xshd + "RuleSet" )! );
        stylesheet.SetAttributeValue( "name", "EmbeddedStylesheet" );
        xml.Add( stylesheet, css.Elements( Xshd + "RuleSet" ).Skip( 1 ) );

        var styleTag = new XElement( tag );
        styleTag.Element( Xshd + "Begin" )!.Value = StyleOpening;
        var styleContent = new XElement( Xshd + "RuleSet",
            styleTag,
            Span( "CData", @"<!\[CDATA\[", @"]]>", new XElement( Xshd + "RuleSet", Import( "EmbeddedStylesheet" ) ) ),
            Import( "EmbeddedStylesheet" ) );
        tag.AddBeforeSelf( Span( "Text", "(?=" + StyleOpening + ")", "(?<=/>)(?!" + StyleOpening + ")|(?=" + StyleClosing + ")", styleContent ) );

        // XML owns the raw quote delimiter. CSS quotes expressed as XML entities stay inside the attribute.
        var declarations = new XElement( Xshd + "RuleSet",
            new XAttribute( "name", "InlineDeclarations" ),
            Rule( "Property", Identifier + @"(?=\s*:)" ),
            Import( "EntitySet" ),
            Rule( "String", "'[^'<>]*'|\"[^\"<>]*\"" ),
            Rule( "CssDimension", Dimension ),
            Rule( "CssFunction", Function ),
            Rule( "Value", Identifier ) );
        xml.Add( declarations );
        foreach ( var quote in new[] { '"', '\'' } )
        {
            tagRules.AddFirst( Span( "AttributeName", @"(?<![-\w.:])style\s*=\s*" + quote,
                quote + "|(?=<)", new XElement( Xshd + "RuleSet", Import( "InlineDeclarations" ) ) ) );
        }
    }

    internal static void ExtendCss( XElement css )
    {
        AddColors( css, "CssDimension", "CssFunction" );
        var main = css.Element( Xshd + "RuleSet" )!;
        var ids = main.Elements( Xshd + "Span" ).Single( span => ( string? ) span.Attribute( "color" ) == "Class" );
        ids.ReplaceWith( Rule( "Class", "[.#]" + Identifier ) );

        var block = css.Elements( Xshd + "RuleSet" ).Single( set => ( string? ) set.Attribute( "name" ) == "CSSBlock" );
        var value = block.Elements( Xshd + "Span" ).Single( span => ( string? ) span.Attribute( "color" ) == "Value" );
        value.Element( Xshd + "RuleSet" )!.Add( Rule( "CssDimension", Dimension ), Rule( "CssFunction", Function ) );
    }

    private static void AddColors( XElement grammar, params string[] names ) => grammar.AddFirst(
        names.Select( name => new XElement( Xshd + "Color", new XAttribute( "name", name ) ) ) );

    private static XElement Import( string rules ) =>
        new( Xshd + "Import", new XAttribute( "ruleSet", rules ) );

    private static XElement Rule( string color, string pattern ) =>
        new( Xshd + "Rule", new XAttribute( "color", color ), pattern );

    private static XElement Span( string color, string begin, string end, XElement rules ) =>
        new( Xshd + "Span",
            new XAttribute( "color", color ),
            new XAttribute( "multiline", true ),
            new XElement( Xshd + "Begin", begin ),
            new XElement( Xshd + "End", end ),
            rules );
}
