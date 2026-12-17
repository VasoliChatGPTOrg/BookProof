using System.Globalization;
using System.Text;
using Vipl.BookProof.Lexicon.Localization;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

public sealed partial class LexiconChecks
{
    // #653 and #440: the input belongs to the reader. Normalize only for search and keep the
    // saved source identity, even when an unreadable dictionary is selected for removal.
    private static async Task LookupPresentation( string folder )
    {
        var path = WriteStarDict( folder, "srpski", [ ( "ljubav", [ .. "osećanje"u8 ] ) ] );
        var dictionary = await ReadDictionaryAsync( path, "sr", cancellationToken: TestContext.Current.CancellationToken );
        var missing = new LexicalDictionarySource( Path.Combine( folder, "lost.ifo" ), "en" );
        LexicalDictionaries dictionaries = new( [ dictionary ], [ ( missing, "Missing file" ) ] );
        var sources = DictionaryLookupText.Sources( dictionaries ).ToArray();
        Assert.True( sources.Length == 2 && sources[ 0 ] == ( path, DictionaryLookupText.Row( dictionary.Info ) ) );
        Assert.True( sources[ 1 ] == ( missing.Path, DictionaryLookupText.Row( missing.Path, "Missing file" ) ) );
        const string word = " љубав ";
        DictionaryLookupQuery query = new( word, " sr-Cyrl " );
        var ( status, articles ) = query.LookUp( dictionaries, OtherScript );
        Assert.True( articles is [ var article ]
            && article.Contains( "ljubav — srpski dictionary", StringComparison.Ordinal )
            && article.EndsWith( "osećanje", StringComparison.Ordinal ) );
        Assert.True( status == string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupFound, 1, word.Trim() ) );
        Assert.True( query.CanOpenOnline );
        Assert.True( query.Choose( DictionaryLookupAction.RemoveDictionary, sources[ 1 ].Path ) == new DictionaryLookupChoice( DictionaryLookupAction.RemoveDictionary, word, "sr-Cyrl", missing.Path ) );
        DictionaryLookupQuery blank = new( null, " " );
        Assert.True( !blank.CanOpenOnline && blank.Choose( DictionaryLookupAction.AddDictionary ) is { Word: "", Language: null, Path: null } );
        var empty = blank.LookUp( dictionaries, OtherScript );
        Assert.True( empty.Articles.IsEmpty && empty.Status == DictionaryUiText.DictionaryLookupNoWord );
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
        var dictionary = await ReadDictionaryAsync( path, "sr", cancellationToken: TestContext.Current.CancellationToken );
        var row = DictionaryLookupText.Row( dictionary.Find( "knjiga", cancellationToken: TestContext.Current.CancellationToken ).Single() ).ReplaceLineEndings( "\n" );
        Assert.Contains( "knjiga — srpski dictionary", row, StringComparison.Ordinal );
        Assert.True( row.EndsWith( "knjiga & reč\nČitaj 2 < 3\n1 < 2 and 3>2 x<5\n<example> &amp;", StringComparison.Ordinal ), row );
        Assert.False( row.Contains( "hidden", StringComparison.Ordinal ) );
    }

    // #653 and #440 extend 15f9df66. Neither a reader's query nor an attributed
    // article should include executable text or style rules, even across inline runs.
    [ Fact( DisplayName = "Lookup skips script and style contents in selections and dictionary articles" ) ]
    public void HiddenContents()
    {
        const string markup = """
            <x:style media="a > b">.hidden { color: red }<!-- </x:style> --> private</x:style>
            <script><![CDATA[let test = "</script>";]]> secret</script>
            <p>co<script>if (a < b) log(a)</script>op<STYLE>body {}</STYLE>erate</p>
            """;
        var start = markup.IndexOf( "co<script>", StringComparison.Ordinal );
        Assert.True( LexicalLookup.LocateInMarkup( markup, markup.Length, 0 ) == ( "cooperate", start ) );
        foreach ( var hidden in new[]
        {
            "hidden",
            "private",
            "let",
            "secret",
            "log",
            "body"
        }

        )
        {
            var offset = markup.IndexOf( hidden, StringComparison.Ordinal );
            Assert.True( offset >= 0 && LexicalLookup.LocateInMarkup( markup, offset, offset ) is null );
            Assert.True( LexicalLookup.LocateInMarkup( markup, offset, offset + hidden.Length ) is null );
        }

        const string after = "<script src='file.js'/><style/><p>&#114;eč</p>";
        Assert.True( LexicalLookup.LocateInMarkup( after, 0, after.Length ) == ( "reč", after.IndexOf( '&' ) ) );
        const string draft = "<script>private</scripted>still hidden";
        Assert.True( LexicalLookup.LocateInMarkup( draft, 0, draft.Length ) is null );
        LexicalDictionaryInfo info = new( "Test", "en", 1, "", "", "example.ifo" );
        LexicalEntry entry = new( "word", [ new( LexicalTextKind.Html, markup ) ] );
        var row = DictionaryLookupText.Row( new LexicalMatch( info, entry, LexicalMatchKind.Exact ) );
        Assert.EndsWith( "\ncooperate", row.ReplaceLineEndings( "\n" ), StringComparison.Ordinal );
    }

    // #653 and #521: a language switch must refresh captions and diagnostics, leaving imported text unchanged.
    [ Fact( DisplayName = "Lookup rows and partial failures use the current dictionary language" ) ]
    public void LocalizedRows()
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
            ( string Culture, string Kind, string Failure )[] languages = [ ( "en", "exact", "cannot be read" ), ( "sr-Latn", "tačno", "ne može da se pročita" ), ( "sr-Cyrl", "тачно", "не може да се прочита" ) ];
            foreach ( var ( culture, kind, failure ) in languages )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
                Assert.True( DictionaryLookupText.Row( match ).ReplaceLineEndings( "\n" ) == $"reč — Original ({kind})\n<word>\n/rêč/" );
                var status = DictionaryLookupText.Status( result );
                Assert.True( status.Contains( "reč", StringComparison.Ordinal )
                    && status.EndsWith( $"words.ifo — {failure}: Read error", StringComparison.Ordinal ) );
                Assert.EndsWith( "Autor\nOpis\nwords.ifo", DictionaryLookupText.Row( info ), StringComparison.Ordinal );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
