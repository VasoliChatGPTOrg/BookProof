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

    private const int ShortestSubtag = 2, LongestSubtag = 3;

    /// <summary>The page of <paramref name="word"/> in the edition of <paramref name="language"/>; null without a word.</summary>
    public static Uri? Address( string? word, string? language )
    {
        var sought = word?.Trim().Normalize();
        return string.IsNullOrEmpty( sought ) ? null : new( $"https://{Edition( language )}.{Host}/wiki/{Uri.EscapeDataString( sought )}" );
    }

    private static string Edition( string? language )
    {
        var primary = language?.Trim().Split( '-', '_' )[ 0 ].ToLowerInvariant() ?? "";
        return primary.Length is >= ShortestSubtag and <= LongestSubtag && primary.All( char.IsAsciiLetterLower ) ? primary : DefaultEdition;
    }
}
