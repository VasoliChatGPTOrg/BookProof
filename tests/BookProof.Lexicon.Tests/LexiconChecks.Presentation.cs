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
        var path = WriteStarDict( folder, "srpski", [ ( "ljubav", [ .. "osećanje"u8 ] ) ] );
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

    // #653 and #440 extend 15f9df66. Neither a reader's query nor an attributed
    // article should include executable text or style rules, even across inline runs.
    private static Task HiddenContents()
    {
        const string markup = """
            <x:style media="a > b">.hidden { color: red }<!-- </x:style> --> private</x:style>
            <script><![CDATA[let test = "</script>";]]> secret</script>
            <p>co<script>if (a < b) log(a)</script>op<STYLE>body {}</STYLE>erate</p>
            """;
        var start = markup.IndexOf( "co<script>", StringComparison.Ordinal );
        Check( LexicalLookup.LocateInMarkup( markup, markup.Length, 0 ) == ( "cooperate", start ) );
        foreach ( var hidden in new[]
        {
            "hidden", "private", "let", "secret", "log", "body"
        } )
        {
            var offset = markup.IndexOf( hidden, StringComparison.Ordinal );
            Check( offset >= 0 && LexicalLookup.LocateInMarkup( markup, offset, offset ) is null );
            Check( LexicalLookup.LocateInMarkup( markup, offset, offset + hidden.Length ) is null );
        }

        const string after = "<script src='file.js'/><style/><p>&#114;eč</p>";
        Check( LexicalLookup.LocateInMarkup( after, 0, after.Length ) == ( "reč", after.IndexOf( '&' ) ) );
        const string draft = "<script>private</scripted>still hidden";
        Check( LexicalLookup.LocateInMarkup( draft, 0, draft.Length ) is null );

        LexicalDictionaryInfo info = new( "Test", "en", 1, "", "", "example.ifo" );
        LexicalEntry entry = new( "word", [ new( LexicalTextKind.Html, markup ) ] );
        var row = DictionaryLookupText.Row( new LexicalMatch( info, entry, LexicalMatchKind.Exact ) );
        Check( row.ReplaceLineEndings( "\n" ).EndsWith( "\ncooperate", StringComparison.Ordinal ) );
        return Task.CompletedTask;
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
