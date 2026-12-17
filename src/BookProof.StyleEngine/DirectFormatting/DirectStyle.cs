namespace Vipl.BookProof.StyleEngine;

internal sealed record DirectStyle( string ClassName, ImmutableSortedDictionary<string, string> Properties )
{
    internal string Selector => "." + NamedStyle.CssIdentifier( ClassName[ .. ClassName.LastIndexOf( '-' ) ] ) + "." + NamedStyle.CssIdentifier( ClassName );

    internal string Css => CssRules.SerializeRule( Selector, Properties );
}

internal sealed record DirectStyleCatalog( string Namespace, int NextClassId, ImmutableArray<DirectStyle> Styles )
{
    internal string ScopeClass => Namespace.TrimEnd( '-' );
}
