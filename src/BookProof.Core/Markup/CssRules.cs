using AngleSharp.Css.Dom;
using System.Globalization;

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
