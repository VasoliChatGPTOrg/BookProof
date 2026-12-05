using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>
/// One declaration that matches an element: its value, the selector and resource that set it, the offset and line of
/// its rule there, whether it wins the cascade, and the ancestor it comes from when the property is inherited.
/// </summary>
public sealed record CssDeclaration( string Property, string Value, bool Important, string Selector, string Origin, int Offset, int Line, bool Applied, string? InheritedFrom = null );

/// <summary>A property of the inspected element: the computed value, the value the cascade specifies, and every declaration that competed for it.</summary>
public sealed record CssPropertyInspection( string Property, string Computed, string? Specified, string? InheritedFrom, ImmutableArray<CssDeclaration> Declarations );

/// <summary>
/// Explains an element's CSS from the stylesheets the Design document attached and the element's own style attribute:
/// which declarations match, which one the cascade applies by importance, origin, specificity and order, and which
/// inherited values come from which ancestor.
/// </summary>
public static class CssInspection
{
    /// <summary>A candidate declaration with the cascade keys that decide between candidates.</summary>
    private sealed record Candidate( CssDeclaration Declaration, bool Inline, Priority Specificity, int Order );

    public static ImmutableArray<CssPropertyInspection> Inspect( DesignDocument model, IElement element, string documentPath )
    {
        var rules = Rules( model, documentPath );
        var own = Winners( Candidates( rules, element, documentPath, model ) );
        var computed = CssEnvironment.ComputedStyle( element );
        var properties = new SortedDictionary<string, CssPropertyInspection>( StringComparer.Ordinal );
        foreach ( var ( property, declarations ) in own )
        {
            var applied = declarations.First( declaration => declaration.Applied );
            properties[ property ] = new( property, computed?.GetPropertyValue( property ) ?? "", applied.Value, null, declarations );
        }

        foreach ( var ancestor in element.Ancestors<IElement>() )
        {
            foreach ( var ( property, declarations ) in Winners( Candidates( rules, ancestor, documentPath, model ) ) )
            {
                if ( properties.ContainsKey( property ) || computed?.GetProperty( property ) is not { CanBeInherited: true } )
                    continue;
                var label = Label( ancestor );
                ImmutableArray<CssDeclaration> inherited = [ .. declarations.Select( declaration => declaration with
                {
                    InheritedFrom = label
                } ) ];
                properties[ property ] = new( property, computed.GetPropertyValue( property ), inherited.First( declaration => declaration.Applied ).Value, label, inherited );
            }
        }

        return [ .. properties.Values ];
    }

    /// <summary>
    /// A lookup of the stylesheet declaration that wins for one property of one element of the document, leaving the
    /// element's own style attribute and inherited values out; the stylesheets are read once for the whole lookup.
    /// </summary>
    internal static Func<IElement, string, CssDeclaration?> StylesheetCascade( DesignDocument model, string documentPath )
    {
        var rules = Rules( model, documentPath );
        return ( element, property ) => Winners( Candidates( rules, element, documentPath, model )
                .Where( candidate => !candidate.Inline && InlineStyle.SameProperty( candidate.Declaration.Property, property ) ) )
            .Select( winner => winner.Declarations[ 0 ] )
            .FirstOrDefault();
    }

    /// <summary>An element's tag with its ID and classes, as Structure shows it.</summary>
    public static string Label( IElement element )
    {
        var label = element.LocalName + ( element.Id is { Length: > 0 } id ? "#" + id : "" );
        return element.ClassList.Length > 0 ? label + "." + string.Join( ".", element.ClassList ) : label;
    }

    /// <summary>Every style rule of the attached and embedded stylesheets, in cascade order, with its resource, offset and line.</summary>
    private static IReadOnlyList<( ICssStyleRule Rule, string Origin, int Offset, int Line )> Rules( DesignDocument model, string documentPath )
    {
        var rules = new List<( ICssStyleRule, string, int, int )>();
        foreach ( var style in model.Document.QuerySelectorAll( HtmlTags.Style ).OfType<IHtmlStyleElement>() )
        {
            if ( style.Sheet is not ICssStyleSheet sheet )
                continue;
            var injected = style.GetAttribute( MarkupAttributes.DataBookproofInjected );
            var text = style.TextContent;
            var start = injected is null && model.CurrentSourceOffset( style ) is { } offset ? model.Source.IndexOf( '>', offset ) + 1 : 0;
            var lines = injected is null ? model.Source[ .. start ].Count( character => character == '\n' ) : 0;
            var cursor = 0;
            foreach ( var rule in sheet.Rules.OfType<ICssStyleRule>().Where( Parsed ) )
            {
                // A rule is found by its first selector followed by a comma or its block, after the previous rule.
                var first = rule.SelectorText.Split( ',' )[ 0 ].Trim();
                var match = first.Length == 0 ? Match.Empty : new Regex( Regex.Escape( first ) + @"(?=\s*[{,])" ).Match( text, cursor );
                var index = match.Success ? match.Index : cursor;
                cursor = match.Success ? match.Index + match.Length : cursor;
                rules.Add( ( rule, injected ?? documentPath, start + index, lines + text[ .. index ].Count( character => character == '\n' ) + 1 ) );
            }
        }

        return rules;
    }

    /// <summary>
    /// AngleSharp.Css keeps a rule whose selector it could not parse, without a selector or selector text, although its
    /// annotations declare both present. Such a rule matches nothing.
    /// </summary>
    private static bool Parsed( ICssStyleRule rule ) => rule is { Selector: { }, SelectorText.Length: > 0 };

    private static IEnumerable<Candidate> Candidates( IReadOnlyList<( ICssStyleRule Rule, string Origin, int Offset, int Line )> rules, IElement element, string documentPath, DesignDocument model )
    {
        for ( var order = 0; order < rules.Count; order ++ )
        {
            var ( rule, origin, offset, line ) = rules[ order ];
            if ( !rule.Selector.Match( element, null ) )
                continue;
            foreach ( var property in rule.Style )
            {
                yield return new( new( property.Name, property.Value, property.IsImportant, rule.SelectorText, origin, offset, line, false ), false, rule.Selector.Specificity, order );
            }
        }

        if ( !element.HasAttribute( MarkupAttributes.Style ) )
        {
            yield break;
        }
        var start = model.CurrentSourceOffset( element ) ?? 0;
        var elementLine = model.Source[ .. Math.Min( start, model.Source.Length ) ].Count( character => character == '\n' ) + 1;
        foreach ( var property in element.GetStyle() )
        {
            yield return new( new( property.Name, property.Value, property.IsImportant, MarkupAttributes.Style, documentPath, start, elementLine, false ), true, default, rules.Count );
        }
    }

    /// <summary>The declarations for each property, the one the cascade applies first and marked.</summary>
    private static IEnumerable<( string Property, ImmutableArray<CssDeclaration> Declarations )> Winners( IEnumerable<Candidate> candidates ) => candidates
        .GroupBy( candidate => candidate.Declaration.Property, StringComparer.Ordinal )
        .Select( group =>
        {
            var ordered = group
                .OrderByDescending( candidate => candidate.Declaration.Important )
                .ThenByDescending( candidate => candidate.Inline )
                .ThenByDescending( candidate => candidate.Specificity )
                .ThenByDescending( candidate => candidate.Order )
                .ToArray();
            ImmutableArray<CssDeclaration> declarations = [ ordered[ 0 ].Declaration with
            {
                Applied = true
            }, .. ordered.Skip( 1 ).Select( candidate => candidate.Declaration ) ];
            return ( group.Key, declarations );
        } );
}
