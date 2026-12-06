using AngleSharp.Css.Dom;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core.Markup;

internal static class CssRules
{
    internal static readonly ImmutableArray<string> BasicColorFunctions = [ "rgb(", "rgba(", "hsl(", "hsla(" ];
    internal const string ImportRule = "@import";
    internal const string FontFaceRule = "@font-face";
    internal const string NamespaceRule = "@namespace";
    internal const string CharsetRule = "@charset";
    internal const string UrlFunctionName = "url";
    internal const string UrlFunction = UrlFunctionName + "(";
    internal const string RootPseudoClass = ":root";
    private const string BeforePseudoElement = "::before";
    private const string AfterPseudoElement = "::after";

    internal static bool GeneratesContent( string selector ) => selector.Contains( BeforePseudoElement, StringComparison.Ordinal ) || selector.Contains( AfterPseudoElement, StringComparison.Ordinal );

    internal static bool HidesContent( ICssStyleDeclaration? style )
        => CssProperties.HidesContent( style?.GetPropertyValue( CssProperties.Display ), style?.GetPropertyValue( CssProperties.Visibility ) );

    internal static string SerializeRule( string selector, IReadOnlyDictionary<string, string> properties ) => selector + " {\n" +
        string.Join( "\n", properties.OrderBy( property => property.Key, StringComparer.Ordinal ).Select( property => $"  {property.Key}: {property.Value};" ) ) + "\n}";

    /// <summary>A stable identity for a property set, independent of display culture and CSS formatting.</summary>
    internal static string PropertyIdentity( IEnumerable<KeyValuePair<string, string>> properties ) => string.Concat(
        properties.OrderBy( pair => pair.Key, StringComparer.Ordinal )
            .Select( pair => string.Create( CultureInfo.InvariantCulture, $"{pair.Key.Length}:{pair.Key}{pair.Value.Length}:{pair.Value}" ) ) );

    /// <summary>
    /// AngleSharp.Css keeps a rule whose selector it could not parse, without a selector or selector text, although its
    /// annotations declare both present. Such a rule matches nothing.
    /// </summary>
    internal static bool Parsed( ICssStyleRule rule ) => rule is { Selector: { }, SelectorText.Length: > 0 };

    /// <summary>
    /// The parsed top-level style rules of a stylesheet in order, each with the offset of its selector in the stylesheet's
    /// text and its one-based line there. A rule is found by its first selector followed by a comma or its block, after
    /// the previous rule; a rule that cannot be found keeps the place the search had reached.
    /// </summary>
    internal static IEnumerable<( ICssStyleRule Rule, int Offset, int Line )> Located( ICssStyleSheet sheet, string text )
    {
        var cursor = 0;
        foreach ( var rule in sheet.Rules.OfType<ICssStyleRule>().Where( Parsed ) )
        {
            ( var index, cursor ) = SelectorPlace( rule, text, cursor );
            yield return ( rule, index, LineAt( text, index ) );
        }
    }

    /// <summary>
    /// Where a rule's first selector stands at or after <paramref name="cursor"/>, followed by a comma or its block, and
    /// where the search goes on; a rule that cannot be found stays at the cursor.
    /// </summary>
    internal static ( int Index, int Next ) SelectorPlace( ICssStyleRule rule, string text, int cursor )
    {
        var first = rule.SelectorText.Split( ',' )[ 0 ].Trim();
        var match = first.Length == 0 ? Match.Empty : new Regex( Regex.Escape( first ) + @"(?=\s*[{,])" ).Match( text, cursor );
        return match.Success ? ( match.Index, match.Index + match.Length ) : ( cursor, cursor );
    }

    /// <summary>The one-based line of an offset in a text.</summary>
    internal static int LineAt( string text, int offset ) => text[ .. offset ].Count( character => character == '\n' ) + 1;

    internal static IEnumerable<ICssRule> Descendants( IEnumerable<ICssRule> rules, CancellationToken cancellationToken = default )
    {
        foreach ( var rule in rules )
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return rule;
            IEnumerable<ICssRule>? children = rule switch
            {
                ICssStyleRule style => style.Rules,
                ICssGroupingRule group => group.Rules,
                ICssKeyframesRule animation => animation.Rules,
                _ => null
            };
            if ( children is null )
                continue;
            foreach ( var child in Descendants( children, cancellationToken ) )
            {
                yield return child;
            }
        }
    }
}
