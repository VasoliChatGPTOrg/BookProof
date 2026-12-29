using System.Text.RegularExpressions;

namespace Vipl.BookProof.Print;

/// <summary>
/// The stylesheets of the book as the flow of one print uses them (#450): each in the documents that link or hold it. The
/// engine asks for a linked stylesheet by its address, so the address names the use the stylesheet is read for, and what it
/// imports is read for the same use.
/// </summary>
/// <param name="selectors">How the selectors of a stylesheet name the documents of the flow.</param>
/// <param name="usedByMost">The uses most documents share.</param>
internal sealed partial class PrintStyleUses( PrintDocumentSelectors selectors, ImmutableHashSet<string> usedByMost )
{
    /// <summary>The query of an address that names a use.</summary>
    private const string Query = "?bookproof-use=";

    /// <summary>The address a stylesheet of the book is linked at for a use, or for every document.</summary>
    internal static string Address( string path, string? use ) => BookRenderContext.ResourceUri( path ).AbsoluteUri + ( use is null ? "" : Query + use );

    /// <summary>The use the address of a stylesheet names, or null for one that every document uses.</summary>
    internal static string? UseOf( Uri address ) => address.Query.StartsWith( Query, StringComparison.Ordinal ) ? address.Query[ Query.Length .. ] : null;

    /// <summary>A stylesheet as the documents of a use read it.</summary>
    internal string Stylesheet( string css, string? use )
    {
        var rewritten = selectors.Rewrite( css, use, use is not null && usedByMost.Contains( use ) );
        return use is null ? rewritten : ImportedAddress().Replace( rewritten, address => address.Value + Query + use );
    }

    /// <summary>The rules a setting of the profile states, for the documents of the flow as well as for its body.</summary>
    internal string ProfileRules( string css ) => selectors.WithDocumentsAsBody( css );

    /// <summary>An import up to the end of its address, which holds neither a query nor a fragment of its own.</summary>
    [ GeneratedRegex( """@import\s+(?:url\(\s*)?(?:"[^"?#]+(?=")|'[^'?#]+(?=')|(?<=\(\s*)[^"'\s)?#]+(?=\s*\)))""", RegexOptions.IgnoreCase ) ]
    private static partial Regex ImportedAddress();
}
