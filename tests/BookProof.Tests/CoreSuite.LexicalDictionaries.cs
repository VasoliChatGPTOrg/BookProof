using System.Buffers.Binary;
using System.Text;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// Offline lexical dictionaries: the StarDict reader and the language-aware lookup (#440).
internal sealed partial class CoreSuite
{
    /// <summary>
    /// Writes a StarDict dictionary as the format specifies it: the .ifo file, the .idx index with big-endian offsets
    /// and lengths, the .dict articles (gzip-compressed as .dict.dz on request) and the .syn forms. Returns the .ifo path.
    /// </summary>
    private static string WriteStarDict( string folder,
        string name,
        ( string Headword, byte[] Article )[] entries,
        string? sequence = "m",
        bool wide = false,
        bool compressed = false,
        ( string Form, int Index )[]? forms = null,
        string version = "2.4.2" )
    {
        var stem = Path.Combine( folder, name );
        using var index = new MemoryStream();
        using var articles = new MemoryStream();
        Span<byte> number = stackalloc byte[ sizeof( long ) ];
        foreach ( var ( headword, article ) in entries )
        {
            index.Write( Encoding.UTF8.GetBytes( headword ) );
            index.WriteByte( 0 );
            if ( wide )
            {
                BinaryPrimitives.WriteUInt64BigEndian( number, ( ulong ) articles.Length );
                index.Write( number );
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian( number, ( uint ) articles.Length );
                index.Write( number[ .. sizeof( int ) ] );
            }

            BinaryPrimitives.WriteUInt32BigEndian( number, ( uint ) article.Length );
            index.Write( number[ .. sizeof( int ) ] );
            articles.Write( article );
        }

        File.WriteAllBytes( stem + ".idx", index.ToArray() );
        if ( compressed )
        {
            using var file = File.Create( stem + ".dict.dz" );
            using var gzip = new GZipStream( file, CompressionLevel.Optimal );
            gzip.Write( articles.ToArray() );
        }
        else
        {
            File.WriteAllBytes( stem + ".dict", articles.ToArray() );
        }

        if ( forms is not null )
        {
            using var list = new MemoryStream();
            foreach ( var ( form, target ) in forms )
            {
                list.Write( Encoding.UTF8.GetBytes( form ) );
                list.WriteByte( 0 );
                BinaryPrimitives.WriteUInt32BigEndian( number, ( uint ) target );
                list.Write( number[ .. sizeof( int ) ] );
            }

            File.WriteAllBytes( stem + ".syn", list.ToArray() );
        }

        File.WriteAllText( stem + ".ifo",
            $"StarDict's dict ifo file\nversion={version}\nbookname={name} dictionary\nwordcount={entries.Length}\nidxfilesize={index.Length}\n"
            + ( wide ? "idxoffsetbits=64\n" : "" ) + "author=Test Lexicographer\ndescription=Written by the test in the StarDict format\n" + ( sequence is null ? "" : $"sametypesequence={sequence}\n" ) );
        return stem + ".ifo";
    }

    /// <summary>Whether loading a dictionary is refused with <typeparamref name="TError"/> and exactly <paramref name="reason"/>.</summary>
    private static async Task<bool> Refuses<TError>( Func<Task> load, string reason ) where TError : Exception
    {
        try
        {
            await load().ConfigureAwait(false);
        }
        catch ( TError error )
        {
            return error.Message == reason;
        }

        return false;
    }

    /// <summary>Runs <paramref name="body"/> with an empty folder for dictionary files and removes the folder afterwards.</summary>
    private static async Task InLexiconFolder( Func<string, Task> body )
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-lexicon" ).FullName;
        try
        {
            await body( folder ).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete( folder, recursive: true );
        }
    }

    private async Task LexicalDictionaryChecks()
    {
        // Issue #440 ("Provider-neutral offline lexical dictionaries distinct from spelling lists; evaluate licensed
        // import format, e.g. StarDict, Unicode words, ... lemma/inflection ..., definitions/POS/translation and
        // attribution, missing/error states"; "Test real dictionary files, missing/ambiguous word ..., cancellation"):
        // the reader takes StarDict files in each of the shapes the format allows and returns articles with the
        // dictionary's attribution; damaged or incomplete files are refused with a reason.
        await Test( "StarDict dictionaries are read plain and compressed, with narrow and wide offsets, typed parts, homographs and listed forms, and damaged files are refused",
            () => InLexiconFolder( async folder =>
            {
                var english = await StarDictDictionary.LoadAsync( WriteStarDict( folder,
                        "english",
                        [
                            ( "Bank", Text( "a proper name" ) ),
                            ( "bank", Text( "an institution that keeps money" ) ),
                            ( "bank", Text( "the land beside a river" ) ),
                            ( "go", Text( "to move from one place to another" ) ),
                            ( "naïve", Text( "showing a lack of experience" ) )
                        ],
                        forms: [ ( "went", 3 ), ( "gone", 3 ), ( "banks", 1 ), ( "broken", 99 ) ] ),
                    "en-GB" ).ConfigureAwait(false);
                Check( english.Info is { Name: "english dictionary", Language: "en-GB", WordCount: 5, Author: "Test Lexicographer", Description: "Written by the test in the StarDict format" } && english.Info.Source.EndsWith( "english.ifo", StringComparison.Ordinal ),
                    "The dictionary does not state its attribution: " + english.Info );

                var bank = english.Find( "bank" );
                Check( bank.Select( match => ( match.Entry.Headword, match.Kind, match.Entry.Parts[ 0 ].Text ) ).SequenceEqual(
                    [
                        ( "bank", LexicalMatchKind.Exact, "an institution that keeps money" ), ( "bank", LexicalMatchKind.Exact, "the land beside a river" ), ( "Bank", LexicalMatchKind.CaseFolded, "a proper name" )
                    ] ) && bank.All( match => match.Dictionary == english.Info && match.Entry.Parts is [ { Kind: LexicalTextKind.Plain } ] ),
                    "Homographs are not all returned, exact spelling first: " + string.Join( " | ", bank.Select( match => $"{match.Entry.Headword}:{match.Kind}" ) ) );
                Check( english.Find( "went" ) is [ { Kind: LexicalMatchKind.Inflected, Entry.Headword: "go" } ] && english.Find( "Gone" ) is [ { Entry.Headword: "go" } ]
                    && english.Find( "banks" ) is [ { Kind: LexicalMatchKind.Inflected, Entry.Headword: "bank" } ] && english.Find( "broken" ).IsEmpty && english.Find( "river" ).IsEmpty,
                    "Listed forms do not lead to their headword, or a form of a missing article is answered" );
                Check( english.Find( "naïve" ) is [ { Kind: LexicalMatchKind.Exact, Entry.Headword: "naïve" } ], "A decomposed spelling does not find the composed headword" );

                // Typed parts without a type sequence, wide offsets and compressed articles.
                var typed = await StarDictDictionary.LoadAsync( WriteStarDict( folder,
                        "typed",
                        [
                            ( "kuća", Joined( Text( "t" ),
                                Text( "kûtɕa" ),
                                [ 0 ],
                                Text( "h" ),
                                Text( "<b>house</b>, home" ),
                                [ 0 ],
                                Text( "W" ),
                                [ 0, 0, 0, 2, 7, 7 ],
                                Text( "m" ),
                                Text( "noun, feminine" ),
                                [ 0 ] ) ),
                            ( "more", Joined( Text( "m" ), Text( "sea" ), [ 0 ] ) )
                        ],
                        sequence: null,
                        wide: true,
                        compressed: true ),
                    null ).ConfigureAwait(false);
                Check( typed.Info.Language is null && typed.Find( "kuća" ) is [ { Entry.Parts: [ { Kind: LexicalTextKind.Phonetic, Text: "kûtɕa" }, { Kind: LexicalTextKind.Html, Text: "<b>house</b>, home" }, { Kind: LexicalTextKind.Plain, Text: "noun, feminine" } ] } ]
                                                   && typed.Find( "more" ) is [ { Entry.Parts: [ { Text: "sea" } ] } ],
                    "Typed parts, wide offsets or compressed articles are not read; a binary part is not skipped" );
                var sequenced = await StarDictDictionary.LoadAsync( WriteStarDict( folder, "sequenced", [ ( "reč", Joined( Text( "rêːtʃ" ), [ 0 ], Text( "word" ) ) ) ], sequence: "tm", version: "3.0.0" ), "sr-Latn" ).ConfigureAwait(false);
                Check( sequenced.Find( "reč" ) is [ { Entry.Parts: [ { Kind: LexicalTextKind.Phonetic, Text: "rêːtʃ" }, { Kind: LexicalTextKind.Plain, Text: "word" } ] } ],
                    "A type sequence of two parts is not read" );

                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                Check( Cancelled( () => english.Find( "bank", cancelled.Token ) ) && await RefusedAsync<OperationCanceledException>( () => StarDictDictionary.LoadAsync( Path.Combine( folder, "english.ifo" ), "en", cancelled.Token ) ).ConfigureAwait(false),
                    "A cancelled lookup or load was not stopped" );

                // Refusals name what is wrong and nothing is written to the folder.
                var files = Directory.GetFiles( folder ).Order().ToArray();
                Check( await Refuses<InvalidDataException>( () => StarDictDictionary.LoadAsync( Path.Combine( folder, "english.idx" ), "en" ), ErrorText.StarDictInfoFileExpected ).ConfigureAwait(false), "A file that is not an .ifo was accepted" );
                File.WriteAllText( Path.Combine( folder, "other.ifo" ), "Some other file\nversion=2.4.2\n" );
                Check( await Refuses<InvalidDataException>( () => StarDictDictionary.LoadAsync( Path.Combine( folder, "other.ifo" ), "en" ), ErrorText.Format( ErrorText.StarDictInfoInvalid, "other.ifo" ) ).ConfigureAwait(false), "A foreign information file was accepted" );
                var old = WriteStarDict( folder, "old", [ ( "a", Text( "b" ) ) ], version: "1.0" );
                Check( await Refuses<InvalidDataException>( () => StarDictDictionary.LoadAsync( old, "en" ), ErrorText.Format( ErrorText.StarDictVersionNotSupported, "1.0" ) ).ConfigureAwait(false), "An unsupported version was accepted" );
                var lonely = WriteStarDict( folder, "lonely", [ ( "a", Text( "b" ) ) ] );
                File.Delete( Path.Combine( folder, "lonely.dict" ) );
                Check( await Refuses<FileNotFoundException>( () => StarDictDictionary.LoadAsync( lonely, "en" ), ErrorText.Format( ErrorText.StarDictFileMissing, "lonely.dict.dz" ) ).ConfigureAwait(false), "A dictionary without its articles was accepted" );
                var damaged = WriteStarDict( folder, "damaged", [ ( "a", Text( "b" ) ) ] );
                File.WriteAllBytes( Path.Combine( folder, "damaged.idx" ), [ ( byte ) 'a', 0, 0, 0 ] );
                Check( await Refuses<InvalidDataException>( () => StarDictDictionary.LoadAsync( damaged, "en" ), ErrorText.Format( ErrorText.StarDictIndexInvalid, "damaged.idx" ) ).ConfigureAwait(false), "A truncated index was accepted" );
                Check( files.All( File.Exists ), "Reading a dictionary removed one of its files" );
            } ) ).ConfigureAwait(false);

        // Issue #440 ("Unicode words, nearest lang/xml:lang, lemma/inflection (Serbian Latin/Cyrillic and English),
        // provider selection, ... missing/error states"; "Test ... missing/ambiguous word, language ..."): the lookup
        // takes the word under an offset, asks only the dictionaries of the word's language, reads a Serbian word in
        // either script, and says whether there is no word, no dictionary or no article.
        await Test( "Lexical lookup takes the Unicode word at an offset, asks the dictionaries of its language, reads Serbian in either script and tells a missing word from a missing dictionary",
            () => InLexiconFolder( async folder =>
            {
                var english = await Load( "en", "en", [ ( "sat", Text( "past tense of sit" ) ), ( "well-being", Text( "the state of being comfortable" ) ) ] ).ConfigureAwait(false);
                var latin = await Load( "sr-latin", "sr-Latn", [ ( "sat", Text( "hour; clock" ) ), ( "ljubav", Text( "love" ) ), ( "Beograd", Text( "the capital of Serbia" ) ) ], [ ( "sati", 0 ) ] ).ConfigureAwait(false);
                var cyrillic = await Load( "sr-cyrillic", "sr-Cyrl", [ ( "књига", Text( "book" ) ) ] ).ConfigureAwait(false);
                var general = await Load( "general", null, [ ( "sat", Text( "an abbreviation" ) ) ] ).ConfigureAwait(false);
                ILexicalDictionary[] all = [ english, latin, cyrillic, general ];

                const string Sentence = "Ljubav je; don’t — well-being, «књига»! 42";
                Check( At( "Ljubav" ) == "Ljubav" && At( "don" ) == "don’t" && At( "well" ) == "well-being" && At( "књига" ) == "књига" && At( "42" ) == "42"
                       && LexicalLookup.WordAt( Sentence, Sentence.IndexOf( ';', StringComparison.Ordinal ) ) == "je" && At( "— ", 0 ) is null && LexicalLookup.WordAt( Sentence, - 1 ) is null
                       && LexicalLookup.WordAt( Sentence, Sentence.Length ) == "42" && LexicalLookup.WordAt( "", 0 ) is null,
                    "The word at an offset is not the Unicode word with its inner apostrophe or hyphen" );

                // In markup the caret or selection gives the word, never a tag or attribute name.
                const string Markup = "<p class='note'>Prva <em>ljubav</em>, друга.</p>";
                Check( LexicalLookup.WordInMarkup( Markup, In( "Prva" ), In( "Prva" ) ) == "Prva" && LexicalLookup.WordInMarkup( Markup, In( "</em>" ), In( "</em>" ) ) == "ljubav"
                    && LexicalLookup.WordInMarkup( Markup, In( "class" ) + 2, In( "class" ) + 2 ) is null && LexicalLookup.WordInMarkup( Markup, In( "<em>" ), In( "</p>" ) ) == "ljubav"
                    && LexicalLookup.WordInMarkup( Markup, In( "</p>" ), In( ", " ) ) == "друга" && LexicalLookup.WordInMarkup( Markup, 0, In( "Prva" ) ) is null && LexicalLookup.WordInMarkup( Markup, In( "em>" ) + 1, In( "em>" ) + 1 ) is null,
                    "The word of a caret or selection in markup is a tag name, or the first selected word is missed" );

                // The same spelling is a different word in each language; only the dictionaries of the language answer.
                var serbian = LexicalLookup.Find( all, "sat", "sr-Latn-RS" );
                var inEnglish = LexicalLookup.Find( all, "sat", "en-US" );
                Check( serbian is { Status: LexicalLookupStatus.Found, Word: "sat", Matches: [ { Entry.Parts: [ { Text: "hour; clock" } ] } ] } && inEnglish.Matches is [ { Entry.Parts: [ { Text: "past tense of sit" } ] } ]
                    && LexicalLookup.Find( all, "sat", null ).Matches.Length == 3 && LexicalLookup.Find( all, "sat", "de" ).Matches is [ { Dictionary.Language: null } ],
                    "A word is not looked up in the dictionaries of its language, with the unassigned one as the fallback" );

                // Serbian is read in either script, and a listed form leads to its headword after an exact one would.
                Check( LexicalLookup.Find( all, "љубав", "sr" ).Matches is [ { Kind: LexicalMatchKind.Transliterated, Entry.Headword: "ljubav" } ]
                       && LexicalLookup.Find( all, "knjiga", "sr-Latn" ).Matches is [ { Kind: LexicalMatchKind.Transliterated, Entry.Headword: "књига", Dictionary.Language: "sr-Cyrl" } ]
                       && LexicalLookup.Find( all, "БЕОГРАД", "sr-Cyrl" ).Matches is [ { Entry.Headword: "Beograd" } ] && LexicalLookup.Find( all, "sati", "sr" ).Matches is [ { Kind: LexicalMatchKind.Inflected, Entry.Headword: "sat" } ]
                       && LexicalLookup.Find( [ english ], "љубав", "en" ).Status == LexicalLookupStatus.NotFound,
                    "A Serbian word is not found in the other script, or another language is transliterated" );

                Check( LexicalLookup.Find( all, "zzz", "sr" ) is { Status: LexicalLookupStatus.NotFound, Matches.IsEmpty: true } && LexicalLookup.Find( [ english ], "sat", "sr" ).Status == LexicalLookupStatus.NoDictionary
                    && LexicalLookup.Find( [], "sat", null ).Status == LexicalLookupStatus.NoDictionary && LexicalLookup.Find( all, " — ", "sr" ).Status == LexicalLookupStatus.NoWord
                    && LexicalLookup.Find( all, "  sat ", "en" ) is { Status: LexicalLookupStatus.Found, Word: "sat" },
                    "A missing word, a missing dictionary and a missing word to look up are not told apart" );
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                Check( Cancelled( () => LexicalLookup.Find( all, "sat", "sr", cancelled.Token ) ), "A cancelled lookup was not stopped" );

                // #440 "Optional explicit online lookup": the address carries only the word, in the edition of its language;
                // an unusable language tag falls back to the default edition and no word gives no address.
                Check( OnlineLexicalLookup.Address( " реч ", "sr-Cyrl" )?.AbsoluteUri == "https://sr.wiktionary.org/wiki/%D1%80%D0%B5%D1%87"
                       && OnlineLexicalLookup.Address( "river bank", null )?.AbsoluteUri == "https://en.wiktionary.org/wiki/river%20bank"
                       && OnlineLexicalLookup.Address( "a/b?c", "x.evil/" )?.AbsoluteUri == "https://en.wiktionary.org/wiki/a%2Fb%3Fc"
                       && OnlineLexicalLookup.Address( "  ", "en" ) is null && OnlineLexicalLookup.Address( null, "en" ) is null,
                    "The online address is not the escaped word in the edition of its language" );
                return;

                Task<StarDictDictionary> Load( string name, string? language, ( string Headword, byte[] Article )[] entries, ( string Form, int Index )[]? forms = null ) =>
                    StarDictDictionary.LoadAsync( WriteStarDict( folder, name, entries, forms: forms ), language );

                string? At( string fragment, int inside = 1 ) => LexicalLookup.WordAt( Sentence, Sentence.IndexOf( fragment, StringComparison.Ordinal ) + inside );
                int In( string fragment ) => Markup.IndexOf( fragment, StringComparison.Ordinal );
            } ) ).ConfigureAwait(false);
        return;

        static byte[] Text( string text ) => Encoding.UTF8.GetBytes( text );

        static byte[] Joined( params byte[][] parts ) => [ .. parts.SelectMany( part => part ) ];
    }
}
