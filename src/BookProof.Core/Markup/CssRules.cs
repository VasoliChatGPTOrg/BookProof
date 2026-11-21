using AngleSharp.Css.Dom;

namespace BookProof.Core.Markup;

internal static class CssRules
{
    internal const string ImportRule = "@import";
    internal const string UrlFunctionName = "url";
    internal const string UrlFunction = UrlFunctionName + "(";
    private const string BeforePseudoElement = "::before";
    private const string AfterPseudoElement = "::after";

    internal static bool GeneratesContent( string selector ) => selector.Contains( BeforePseudoElement, StringComparison.Ordinal ) || selector.Contains( AfterPseudoElement, StringComparison.Ordinal );

    internal static bool HidesContent( ICssStyleDeclaration? style )
        => CssProperties.HidesContent( style?.GetPropertyValue( CssProperties.Display ), style?.GetPropertyValue( CssProperties.Visibility ) );

    internal static string SerializeRule( string selector, IReadOnlyDictionary<string, string> properties ) => selector + " {\n" +
        string.Join( "\n", properties.OrderBy( property => property.Key, StringComparer.Ordinal ).Select( property => $"  {property.Key}: {property.Value};" ) ) + "\n}";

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
