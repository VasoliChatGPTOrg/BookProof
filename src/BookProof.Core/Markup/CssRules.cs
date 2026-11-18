using AngleSharp.Css.Dom;

namespace BookProof.Core.Markup;

internal static class CssRules
{
    internal static bool HidesContent( ICssStyleDeclaration? style )
        => style?.GetPropertyValue( CssProperties.Display ) == "none" ||
            style?.GetPropertyValue( CssProperties.Visibility ) is "hidden" or "collapse";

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
