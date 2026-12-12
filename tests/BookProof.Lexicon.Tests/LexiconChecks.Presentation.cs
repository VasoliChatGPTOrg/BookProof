using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Lexicon.Tests;

internal static partial class LexiconChecks
{
    // #653 and #440: dictionary markup is displayed as text. A quoted greater-than sign must not reveal the rest of the tag.
    private static async Task ArticleText( string folder )
    {
        const string article = """
            <span title="hidden > detail">knj</span><i>iga</i> &amp; reč<!-- note > hidden -->
            <b data-label='hidden > detail'>Čitaj</b> 2 &lt; 3
            1 < 2 and 3>2<br/>x<5
            <![CDATA[<example> &amp;]]>
            """;
        var path = WriteStarDict( folder, "srpski", [ ( "knjiga", Encoding.UTF8.GetBytes( article ) ) ], "h" );
        var dictionary = await ReadDictionaryAsync( path, "sr" );
        var row = DictionaryLookupText.Row( dictionary.Find( "knjiga" ).Single() ).ReplaceLineEndings( "\n" );
        Check( row.Contains( "knjiga — srpski dictionary", StringComparison.Ordinal ) );
        Check( row.EndsWith( "knjiga & reč\nČitaj 2 < 3\n1 < 2 and 3>2 x<5\n<example> &amp;", StringComparison.Ordinal ), row );
        Check( !row.Contains( "hidden", StringComparison.Ordinal ) );
    }

    // #653 and #521: a language switch must refresh captions and diagnostics, leaving imported text unchanged.
    private static Task LocalizedRows()
    {
        LexicalDictionaryInfo info = new( "Original", "sr", 1, "Autor", "Opis", "words.ifo" );
        LexicalEntry entry = new( "reč", [ new( LexicalTextKind.Plain, " <word> " ), new( LexicalTextKind.Phonetic, " rêč " ) ] );
        LexicalMatch match = new( info, entry, LexicalMatchKind.Exact );
        LexicalLookupResult result = new( LexicalLookupStatus.Found, "reč", "sr", [ match ] )
        {
            Failures = [ ( info, "Read error" ) ]
        };
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            ( string Culture, string Kind, string Failure )[] languages =
            [
                ( "en", "exact", "cannot be read" ),
                ( "sr-Latn", "tačno", "ne može da se pročita" ),
                ( "sr-Cyrl", "тачно", "не може да се прочита" )
            ];
            foreach ( var ( culture, kind, failure ) in languages )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
                Check( DictionaryLookupText.Row( match ).ReplaceLineEndings( "\n" ) == $"reč — Original ({kind})\n<word>\n/rêč/" );
                var status = DictionaryLookupText.Status( result );
                Check( status.Contains( "reč", StringComparison.Ordinal ) && status.EndsWith( $"words.ifo — {failure}: Read error", StringComparison.Ordinal ) );
                Check( DictionaryLookupText.Row( info ).EndsWith( "Autor\nOpis\nwords.ifo", StringComparison.Ordinal ) );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
        return Task.CompletedTask;
    }
}
