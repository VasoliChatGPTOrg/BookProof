using System.Globalization;
using System.Text;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.Lexicon.Tests;

internal static partial class LexiconChecks
{
    // #653 and #440: the input belongs to the reader. Normalize only for search and keep the
    // saved source identity, even when an unreadable dictionary is selected for removal.
    private static async Task LookupPresentation( string folder )
    {
        var path = WriteStarDict( folder, "srpski", [ ( "ljubav", Encoding.UTF8.GetBytes( "osećanje" ) ) ] );
        var dictionary = await ReadDictionaryAsync( path, "sr" );
        var missing = new LexicalDictionarySource( Path.Combine( folder, "lost.ifo" ), "en" );
        LexicalDictionaries dictionaries = new( [ dictionary ], [ ( missing, "Missing file" ) ] );
        var sources = DictionaryLookupText.Sources( dictionaries ).ToArray();
        Check( sources.Length == 2 && sources[ 0 ] == ( path, DictionaryLookupText.Row( dictionary.Info ) ) );
        Check( sources[ 1 ] == ( missing.Path, DictionaryLookupText.Row( missing.Path, "Missing file" ) ) );

        const string word = " љубав ";
        DictionaryLookupQuery query = new( word, " sr-Cyrl " );
        var ( status, articles ) = query.LookUp( dictionaries, OtherScript );
        Check( articles is [ var article ] && article.Contains( "ljubav — srpski dictionary", StringComparison.Ordinal ) &&
            article.EndsWith( "osećanje", StringComparison.Ordinal ) );
        Check( status == string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupFound, 1, word.Trim() ) );
        Check( query.CanOpenOnline );
        Check( query.Choose( DictionaryLookupAction.RemoveDictionary, sources[ 1 ].Path ) ==
            new DictionaryLookupChoice( DictionaryLookupAction.RemoveDictionary, word, "sr-Cyrl", missing.Path ) );

        DictionaryLookupQuery blank = new( null, " " );
        Check( !blank.CanOpenOnline && blank.Choose( DictionaryLookupAction.AddDictionary ) is { Word: "", Language: null, Path: null } );
        var empty = blank.LookUp( dictionaries, OtherScript );
        Check( empty.Articles.IsEmpty && empty.Status == DictionaryUiText.DictionaryLookupNoWord );
    }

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
