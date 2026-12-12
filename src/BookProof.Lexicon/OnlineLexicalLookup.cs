using System.Text;

namespace Vipl.BookProof.Lexicon;

/// <summary>
/// The address of a word's page in the online dictionary of its language (#440). Building the address sends nothing;
/// the word leaves the computer only when the address is opened at the user's explicit request.
/// </summary>
public static class OnlineLexicalLookup
{
    /// <summary>The edition used when the word has no language or its language tag is not a plain primary subtag.</summary>
    private const string DefaultEdition = "en";

    private const string Host = "wiktionary.org";

    // https://www.mediawiki.org/wiki/Manual:Page_title limits a base name before URI escaping.
    private const int MaximumTitleBytes = 255;

    private const int ShortestSubtag = 2, LongestSubtag = 3;

    /// <summary>The page of <paramref name="word"/> in the edition of <paramref name="language"/>; null without a word or a usable address.</summary>
    public static Uri? Address( string? word, string? language )
    {
        if ( !LexicalLookup.TryQuery( word, out var sought ) || Encoding.UTF8.GetByteCount( sought ) > MaximumTitleBytes )
            return null;

        var url = $"https://{Edition( language )}.{Host}/wiki/{Uri.EscapeDataString( sought )}";
        return Uri.TryCreate( url, UriKind.Absolute, out var address ) ? address : null;
    }

    private static string Edition( string? language )
    {
        var primary = language?.Trim().Split( '-', '_' )[ 0 ].ToLowerInvariant() ?? "";
        return primary.Length is >= ShortestSubtag and <= LongestSubtag && primary.All( char.IsAsciiLetterLower ) ? primary : DefaultEdition;
    }
}
