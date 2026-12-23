using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

// Offline lexical dictionaries: the StarDict reader and the language-aware lookup (#440).
public sealed partial class LexiconChecks
{
    public LexiconChecks() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    // #440. A broken dictionary must report one specific failure, even when the search returns no matches.
    private static void AssertIncompleteLookup( ILexicalDictionary dictionary, string word, string expected )
    {
        var result = Find( [ dictionary ], word, "en", cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( LexicalLookupStatus.Incomplete, result.Status );
        Assert.Empty( result.Matches );
        Assert.Equal( expected, Assert.Single( result.Failures ).Reason );
    }

    private static void AssertInflection( StarDictDictionary dictionary, string word, string headword )
    {
        var match = Assert.Single( dictionary.Find( word, cancellationToken: TestContext.Current.CancellationToken ) );
        Assert.Equal( LexicalMatchKind.Inflected, match.Kind );
        Assert.Equal( headword, match.Entry.Headword );
    }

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
            $"StarDict's dict ifo file\nversion={version}\nbookname={name} dictionary\nwordcount={entries.Length}\nidxfilesize={index.Length}\n" + ( wide ? "idxoffsetbits=64\n" : "" ) + "author=Test Lexicographer\ndescription=Written by the test in the StarDict format\n" + ( sequence is null ? "" : $"sametypesequence={sequence}\n" ) );
        return stem + ".ifo";
    }

    /// <summary>Whether loading a dictionary is refused with <typeparamref name="TError"/> and exactly <paramref name="reason"/>.</summary>
    private static async Task<bool> Refuses<TError>( Func<Task> load, string? reason = null )
        where TError : Exception
    {
        try
        {
            await load();
        }
        catch ( TError error )
        {
            return reason is null || error.Message == reason;
        }

        return false;
    }

    /// <summary>Runs <paramref name="body"/> with an empty folder for dictionary files and removes the folder afterwards.</summary>
    private static async Task InLexiconFolder( Func<string, Task> body )
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-lexicon" ).FullName;
        try
        {
            await body( folder );
        }
        finally
        {
            Directory.Delete( folder, recursive: true );
        }
    }

    private static async Task CheckDeclaredIndexTotals( string folder )
    {
        var path = WriteStarDict( folder, "short", [ ( "bank", [ .. "a riverbank"u8 ] ), ( "book", [ .. "a bound work"u8 ] ) ] );
        var indexPath = Path.ChangeExtension( path, ".idx" );
        var index = await File.ReadAllBytesAsync( indexPath, CancellationToken.None );
        var retained = index.Length / 2;
        await File.WriteAllBytesAsync( indexPath, index.AsMemory( 0, retained ), CancellationToken.None );
        var header = ( await File.ReadAllTextAsync( path, CancellationToken.None ) ).ReplaceLineEndings( "\n" );
        await File.WriteAllTextAsync( path, header.Replace( "wordcount=2\n", "wordcount=1\n", StringComparison.Ordinal ), CancellationToken.None );
        Assert.True( await Refuses<InvalidDataException>( Load, "The StarDict file short.idx is damaged." ), "The shortened index matched the original file size" );
        var revisedSize = header.Replace( FormattableString.Invariant( $"idxfilesize={index.Length}\n" ), FormattableString.Invariant( $"idxfilesize={retained}\n" ), StringComparison.Ordinal );
        await File.WriteAllTextAsync( path, revisedSize, CancellationToken.None );
        Assert.True( await Refuses<InvalidDataException>( Load, "The StarDict file short.idx is damaged." ), "The original word count accepted a missing entry" );
        await File.WriteAllTextAsync( path,
            header.Replace( "wordcount=2\n", "", StringComparison.Ordinal ).Replace( FormattableString.Invariant( $"idxfilesize={index.Length}\n" ), "", StringComparison.Ordinal ),
            CancellationToken.None );
        var legacy = await Load();
        Assert.True( legacy.Info.WordCount == 1
            && legacy.Find( "bank", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Headword: "bank" } ], "A dictionary with no declared totals was refused" );
        return;
        Task<StarDictDictionary> Load() => ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken );
    }

    private static async Task CheckDeclaredFormCount( string folder )
    {
        var path = WriteStarDict( folder, "forms", [ ( "bank", [ .. "a riverbank"u8 ] ) ], forms: [ ( "banks", 0 ), ( "riverbank", 0 ) ] );
        var header = await File.ReadAllTextAsync( path, CancellationToken.None );
        await File.AppendAllTextAsync( path, "synwordcount=2\n", CancellationToken.None );
        var dictionary = await Load();
        AssertInflection( dictionary, "banks", "bank" );
        AssertInflection( dictionary, "riverbank", "bank" );
        var formPath = Path.ChangeExtension( path, ".syn" );
        await using ( var forms = File.OpenWrite( formPath ) )
        {
            forms.SetLength( "banks"u8.Length + 1 + sizeof( uint ) );
        }

        const string damaged = "The StarDict file forms.syn is damaged.";
        Assert.True( await Refuses<InvalidDataException>( Load, damaged ), "A shortened form file matched the original count" );
        File.Delete( formPath );
        Assert.True( await Refuses<InvalidDataException>( Load, damaged ), "Missing forms matched a nonzero declared count" );
        await File.WriteAllTextAsync( path, header, CancellationToken.None );
        var legacy = await Load();
        Assert.True( legacy.Find( "bank", cancellationToken: TestContext.Current.CancellationToken ) is [ { Kind: LexicalMatchKind.Exact } ], "A header without a declared synonym count was refused" );
        return;
        Task<StarDictDictionary> Load() => ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken );
    }

    // #653 and #646: the installed module supplies both the selection handler and its placements without either host. Since #440 the module brings the
    // Dictionary group of the Reading page itself, so the look-up's third place is in that group (ReadingGroup) and not on a surface of the host.
    [ Fact( DisplayName = "The dictionary module registers one handler for reading and editing" ) ]
    public Task DictionaryRegistration() => InLexiconFolder( folder =>
    {
        var module = new DictionaryModule();
        var command = Assert.Single( module.Definitions, definition => definition.Id == "dictionary-lookup" );
        Assert.Equal( ContentCommandScope.All, command.RequiredContentScope );
        // #668: the modal fallback and the command router must share a single lookup handler.
        using var reader = new ReadingWindow( folder );
        var lookup = Assert.Single( reader.Get<IEnumerable<IStudioContentCommand>>().OfType<DictionaryLookupCommand>() );
        Assert.Same( reader.Get<DictionaryLookupCommand>(), lookup );
        Assert.True( module.Placements.All( item => item.Id == command.Id ) );
        Assert.True( module.Placements.Select( item => item.Surface ).ToHashSet().SetEquals( [ StudioCommandSurface.ProofingDictionaries, StudioCommandSurface.DesignText ] ) );
        return Task.CompletedTask;
    } );

    // #667 routes the #521, #653 and #659 runtime checks to the owner of the packaged resources.
    [ Fact( DisplayName = "Lexicon translates every interface template in both Serbian scripts" ) ]
    public async Task SerbianCatalog()
    {
        await SerbianCatalogChecks.Verify( DictionaryUiText.Resources );
    }

    // Issue #440 ("Provider-neutral offline lexical dictionaries distinct from spelling lists; evaluate licensed
    // import format, e.g. StarDict, Unicode words, ... lemma/inflection ..., definitions/POS/translation and
    // attribution, missing/error states"; "Test real dictionary files, missing/ambiguous word ..., cancellation"):
    // the reader takes StarDict files in each of the shapes the format allows and returns articles with the
    // dictionary's attribution; damaged or incomplete files are refused with a reason.
    [ Fact( DisplayName = "StarDict dictionaries are read plain and compressed, with narrow and wide offsets, typed parts, homographs and listed forms, and damaged files are refused" ) ]
    public async Task StarDictFormats()
    {
        await InLexiconFolder( async folder =>
        {
            var english = await ReadDictionaryAsync( WriteStarDict( folder,
                "english",
                [ ( "Bank", Text( "a proper name" ) ),
                    ( "bank", Text( "an institution that keeps money" ) ),
                    ( "bank", Text( "the land beside a river" ) ),
                    ( "go", Text( "to move from one place to another" ) ),
                    ( "naïve", Text( "showing a lack of experience" ) ) ],
                forms: [ ( "went", 3 ), ( "gone", 3 ), ( "banks", 1 ), ( "broken", 99 ) ] ),
                "en-GB",
                cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( english.Info is { Name: "english dictionary", Language: "en-GB", WordCount: 5, Author: "Test Lexicographer", Description: "Written by the test in the StarDict format" }
                && english.Info.Source.EndsWith( "english.ifo", StringComparison.Ordinal ),
                "The dictionary does not state its attribution: " + english.Info );
            var bank = english.Find( "bank", cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( bank.Select( match => ( match.Entry.Headword, match.Kind, match.Entry.Parts[ 0 ].Text ) ).SequenceEqual( [ ( "bank", LexicalMatchKind.Exact, "an institution that keeps money" ), ( "bank", LexicalMatchKind.Exact, "the land beside a river" ), ( "Bank", LexicalMatchKind.CaseFolded, "a proper name" ) ] )
                && bank.All( match => match.Dictionary == english.Info
                && match.Entry.Parts is [ { Kind: LexicalTextKind.Plain } ] ),
                "Homographs are not all returned, exact spelling first: " + string.Join( " | ", bank.Select( match => $"{match.Entry.Headword}:{match.Kind}" ) ) );
            AssertInflection( english, "went", "go" );
            Assert.Equal( "go", Assert.Single( english.Find( "Gone", cancellationToken: TestContext.Current.CancellationToken ) ).Entry.Headword );
            AssertInflection( english, "banks", "bank" );
            Assert.Empty( english.Find( "broken", cancellationToken: TestContext.Current.CancellationToken ) );
            Assert.Empty( english.Find( "river", cancellationToken: TestContext.Current.CancellationToken ) );
            Assert.True( english.Find( "naïve", cancellationToken: TestContext.Current.CancellationToken ) is [ { Kind: LexicalMatchKind.Exact, Entry.Headword: "naïve" } ], "A decomposed spelling does not find the composed headword" );
            // Typed parts without a type sequence, wide offsets and compressed articles.
            var typed = await ReadDictionaryAsync( WriteStarDict( folder,
                "typed",
                [ ( "kuća", Joined( Text( "t" ),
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
                    ( "more", Joined( Text( "m" ), Text( "sea" ), [ 0 ] ) ) ],
                sequence: null,
                wide: true,
                compressed: true ),
                null,
                cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( typed.Info.Language is null
                && typed.Find( "kuća", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Parts: [ { Kind: LexicalTextKind.Phonetic, Text: "kûtɕa" }, { Kind: LexicalTextKind.Html, Text: "<b>house</b>, home" }, { Kind: LexicalTextKind.Plain, Text: "noun, feminine" } ] } ]
                && typed.Find( "more", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Parts: [ { Text: "sea" } ] } ],
                "Typed parts, wide offsets or compressed articles are not read; a binary part is not skipped" );
            var sequenced = await ReadDictionaryAsync( WriteStarDict( folder, "sequenced", [ ( "reč", Joined( Text( "rêːtʃ" ), [ 0 ], Text( "word" ) ) ) ], sequence: "tm", version: "3.0.0" ),
                "sr-Latn",
                cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( sequenced.Find( "reč", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Parts: [ { Kind: LexicalTextKind.Phonetic, Text: "rêːtʃ" }, { Kind: LexicalTextKind.Plain, Text: "word" } ] } ],
                "A type sequence of two parts is not read" );
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            Assert.True( await Refuses<OperationCanceledException>( () => Task.FromResult( english.Find( "bank", cancelled.Token ) ) )
                && await Refuses<OperationCanceledException>( () => ReadDictionaryAsync( Path.Combine( folder, "english.ifo" ), "en", cancelled.Token ) ),
                "A cancelled lookup or load was not stopped" );
            // #653: package consumers can cancel a miss, or stop loading after the raw index was read.
            Assert.True( await Refuses<OperationCanceledException>( () => Task.FromResult( english.Find( "missing", cancelled.Token ) ) ), "A cancelled lookup returned an empty result" );
            using var indexing = new CancellationTokenSource();
            Assert.True( await Refuses<OperationCanceledException>( () => StarDictDictionary.LoadAsync( Path.Combine( folder, "sequenced.ifo" ), "sr-Latn", tag =>
            {
                indexing.Cancel();
                return tag;
            }, indexing.Token ) ),
                "Loading a dictionary without forms returned an index after cancellation" );
            // Refusals name what is wrong and nothing is written to the folder.
            var files = Directory.GetFiles( folder ).Order().ToArray();
            Assert.True( await Refuses<InvalidDataException>( () => ReadDictionaryAsync( Path.Combine( folder, "english.idx" ), "en", CancellationToken.None ), "Choose the .ifo file of a StarDict dictionary." ), "A file that is not an .ifo was accepted" );
            await File.WriteAllTextAsync( Path.Combine( folder, "other.ifo" ), "Some other file\nversion=2.4.2\n", CancellationToken.None );
            Assert.True( await Refuses<InvalidDataException>( () => ReadDictionaryAsync( Path.Combine( folder, "other.ifo" ), "en", CancellationToken.None ), "other.ifo is not a StarDict dictionary information file." ), "A foreign information file was accepted" );
            var old = WriteStarDict( folder, "old", [ ( "a", Text( "b" ) ) ], version: "1.0" );
            Assert.True( await Refuses<InvalidDataException>( () => ReadDictionaryAsync( old, "en", CancellationToken.None ), "StarDict version “1.0” is not supported." ), "An unsupported version was accepted" );
            var lonely = WriteStarDict( folder, "lonely", [ ( "a", Text( "b" ) ) ] );
            File.Delete( Path.Combine( folder, "lonely.dict" ) );
            Assert.True( await Refuses<FileNotFoundException>( () => ReadDictionaryAsync( lonely, "en", CancellationToken.None ), "The StarDict file lonely.dict.dz is missing." ), "A dictionary without its articles was accepted" );
            var damaged = WriteStarDict( folder, "damaged", [ ( "a", Text( "b" ) ) ] );
            File.WriteAllBytes( Path.Combine( folder, "damaged.idx" ), "a\0\0\0"u8 );
            var damagedHeader = await File.ReadAllTextAsync( damaged, CancellationToken.None );
            await File.WriteAllTextAsync( damaged, damagedHeader.Replace( "idxfilesize=10\n", "idxfilesize=4\n", StringComparison.Ordinal ), CancellationToken.None );
            Assert.True( await Refuses<InvalidDataException>( () => ReadDictionaryAsync( damaged, "en", CancellationToken.None ), "The StarDict file damaged.idx is damaged." ), "A truncated index was accepted" );
            Assert.True( files.All( File.Exists ), "Reading a dictionary removed one of its files" );
        } );
    }

    // Issues #440 and #653: dropping a complete index record leaves the remaining entries readable, but
    // the declared index size and word count must expose the loss. An older header may omit both fields.
    [ Fact( DisplayName = "StarDict rejects a missing complete index record when either declared total disagrees" ) ]
    public async Task IndexTotals()
    {
        await InLexiconFolder( CheckDeclaredIndexTotals );
    }

    // Issues #440 and #653: StarDictFileFormat sections {1} and {2} allow a gzip index and define idxfilesize
    // as its uncompressed byte count. Lookup and validation must work without a companion plain index.
    [ Fact( DisplayName = "StarDict opens a gzip index and checks its uncompressed size" ) ]
    public async Task CompressedIndex()
    {
        await InLexiconFolder( async folder =>
        {
            var path = WriteStarDict( folder, "gzip-index", [ ( "bank", Text( "a riverbank" ) ) ] );
            var plain = Path.ChangeExtension( path, ".idx" );
            var compressed = plain + ".gz";
            var index = await File.ReadAllBytesAsync( plain, CancellationToken.None );
            await using ( var file = File.Create( compressed ) )
            {
                await using ( var gzip = new GZipStream( file, CompressionLevel.Optimal ) )
                {
                    await gzip.WriteAsync( index.AsMemory(), CancellationToken.None );
                }
            }

            File.Delete( plain );
            var dictionary = await ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( dictionary.Find( "bank", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry: { Headword: "bank", Parts: [ { Text: "a riverbank" } ] } } ], "The compressed index did not resolve the original article" );
            var header = await File.ReadAllTextAsync( path, CancellationToken.None );
            var compressedLength = new FileInfo( compressed ).Length;
            await File.WriteAllTextAsync( path,
                header.Replace( FormattableString.Invariant( $"idxfilesize={index.Length}\n" ), FormattableString.Invariant( $"idxfilesize={compressedLength}\n" ), StringComparison.Ordinal ),
                CancellationToken.None );
            Assert.True( await Refuses<InvalidDataException>( () => ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken ), "The StarDict file gzip-index.idx.gz is damaged." ), "The compressed byte count was accepted as the declared uncompressed index size" );
        } );
    }

    // Issues #440 and #653: StarDictFileFormat sections {2} and {4} record the number of synonym entries in the
    // header. Losing a whole entry or the form file must be reported even when the headwords are still readable.
    [ Fact( DisplayName = "StarDict checks the declared synonym count and still reads older headers without it" ) ]
    public async Task SynonymCount()
    {
        await InLexiconFolder( CheckDeclaredFormCount );
    }

    // #440 and #653: the packaged library manages saved dictionaries through a source store. A refused write
    // or cancelled import must leave the saved list and open dictionaries intact. Warm reads also honor cancellation,
    // and removal keeps the files.
    [ Fact( DisplayName = "The library retains its dictionaries on refusal and cancellation and forgets them without deleting files" ) ]
    public async Task LibraryRefusal()
    {
        await InLexiconFolder( async folder =>
        {
            var path = WriteStarDict( folder, "library", [ ( "bank", Text( "land beside a river" ) ) ] );
            var store = new MemorySourceStore();
            var library = new LexicalDictionaryLibrary( store, tag => tag );
            Assert.True( await library.AddAsync( path, "en", CancellationToken.None ) is null
                && library.Sources.IsEmpty, "A refused import changed the sources" );
            store.AcceptsWrites = true;
            using var cancellation = new CancellationTokenSource();
            var cancelled = new LexicalDictionaryLibrary( store, tag =>
            {
                cancellation.Cancel();
                return tag;
            } );
            Assert.True( await Refuses<OperationCanceledException>( () => cancelled.AddAsync( path, "en", cancellation.Token ) )
                && library.Sources.IsEmpty, "A cancelled import wrote its source" );
            Assert.True( await library.AddAsync( path, "en", CancellationToken.None ) is { Language: "en" }
                && library.Sources is [ { Path: var remembered } ]
                && remembered == path, "The validated source was not saved" );
            var reopened = new LexicalDictionaryLibrary( store, tag => tag );
            var loaded = await reopened.LoadAsync( CancellationToken.None );
            Assert.True( loaded is { Available: [ var dictionary ], Unavailable.IsEmpty: true }
                && dictionary.Find( "bank", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Parts: [ { Text: "land beside a river" } ] } ],
                "A new library did not read the saved dictionary" );
            // Issues #440 and #653: a well-formed index must still point inside the actual articles before a dictionary is saved.
            var shortArticles = WriteStarDict( folder, "short", [ ( "a", Text( "long article" ) ) ] );
            await File.WriteAllBytesAsync( Path.ChangeExtension( shortArticles, ".dict" ), [ 0 ], CancellationToken.None );
            Assert.True( await Refuses<InvalidDataException>( () => reopened.AddAsync( shortArticles, "en", CancellationToken.None ), "The StarDict file short.idx is damaged." ), "Import accepted an article past the end of a plain dictionary" );
            var wideOffset = WriteStarDict( folder, "wide", [ ( "a", Text( "article" ) ) ], wide: true, compressed: true );
            var wideIndexPath = Path.ChangeExtension( wideOffset, ".idx" );
            var wideIndex = await File.ReadAllBytesAsync( wideIndexPath, CancellationToken.None );
            BinaryPrimitives.WriteUInt64BigEndian( wideIndex.AsSpan( "a\0"u8.Length ), ulong.MaxValue );
            await File.WriteAllBytesAsync( wideIndexPath, wideIndex, CancellationToken.None );
            Assert.True( await Refuses<InvalidDataException>( () => reopened.AddAsync( wideOffset, "en", CancellationToken.None ), "The StarDict file wide.idx is damaged." )
                && reopened.Sources.Length == 1, "An out-of-bounds index was accepted or changed the saved list" );
            Assert.True( await Refuses<OperationCanceledException>( () => reopened.LoadAsync( cancellation.Token ) ), "A cancelled lookup returned its cached dictionary" );
            // Issues #440 and #653: importing the same file by an absolute path alias replaces its language and cache entry.
            var alias = Path.Combine( folder, ".", Path.GetFileName( path ) );
            Assert.True( await reopened.AddAsync( alias, "sr", CancellationToken.None ) is { Language: "sr" }
                && reopened.Sources is [ { Language: "sr" } source ]
                && source.Path == path, "Re-importing an alias duplicated the saved dictionary" );
            var updated = await reopened.LoadAsync( CancellationToken.None );
            Assert.True( updated.Available is [ { Info.Language: "sr" } ], "The store kept serving the old cached language after re-import" );
            store.AcceptsWrites = false;
            Assert.True( !reopened.Remove( path )
                && reopened.Sources.Length == 1
                && ( await reopened.LoadAsync( CancellationToken.None ) ).Available.SequenceEqual( updated.Available ), "A refused removal changed the saved list or evicted the open dictionary" );
            store.AcceptsWrites = true;
            Assert.True( reopened.Remove( alias )
                && reopened.Sources.IsEmpty
                && File.Exists( path )
                && File.Exists( Path.ChangeExtension( path, ".dict" ) )
                && File.Exists( Path.ChangeExtension( path, ".idx" ) ),
                "Removing a source did not forget it or deleted its files" );
        } );
    }

    // Issue #440 ("Unicode words, nearest lang/xml:lang, lemma/inflection (Serbian Latin/Cyrillic and English),
    // provider selection, ... missing/error states"; "Test ... missing/ambiguous word, language ..."): the lookup
    // takes the word under an offset, asks only the dictionaries of the word's language, reads a Serbian word in
    // either script, and says whether there is no word, no dictionary or no article.
    [ Fact( DisplayName = "Lexical lookup takes the Unicode word at an offset, asks the dictionaries of its language, reads Serbian in either script and tells a missing word from a missing dictionary" ) ]
    public async Task UnicodeLookup()
    {
        await InLexiconFolder( async folder =>
        {
            var english = await Load( "en", "en", [ ( "sat", Text( "past tense of sit" ) ), ( "well-being", Text( "the state of being comfortable" ) ) ] );
            var latin = await Load( "sr-latin", "sr-Latn", [ ( "sat", Text( "hour; clock" ) ), ( "ljubav", Text( "love" ) ), ( "Beograd", Text( "the capital of Serbia" ) ) ], [ ( "sati", 0 ) ] );
            var cyrillic = await Load( "sr-cyrillic", "sr-Cyrl", [ ( "књига", Text( "book" ) ) ] );
            var general = await Load( "general", null, [ ( "sat", Text( "an abbreviation" ) ) ] );
            ILexicalDictionary[] all = [ english, latin, cyrillic, general ];
            const string sentence = "Ljubav je; don’t — well-being, «књига»! 42";
            Assert.True( At( "Ljubav" ) == "Ljubav"
                && At( "don" ) == "don’t"
                && At( "well" ) == "well-being"
                && At( "књига" ) == "књига"
                && At( "42" ) == "42"
                && LexicalLookup.WordAt( sentence, sentence.IndexOf( ';', StringComparison.Ordinal ) ) == "je"
                && At( "— ", 0 ) is null
                && LexicalLookup.WordAt( sentence, - 1 ) is null
                && LexicalLookup.WordAt( sentence, sentence.Length ) == "42"
                && LexicalLookup.WordAt( "", 0 ) is null,
                "The word at an offset is not the Unicode word with its inner apostrophe or hyphen" );
            // In markup the caret or selection gives the word, never a tag or attribute name.
            const string markup = "<p class='note'>Prva <em>ljubav</em>, друга.</p>";
            Assert.True( WordInMarkup( markup, In( "Prva" ), In( "Prva" ) ) == "Prva"
                && WordInMarkup( markup, In( "</em>" ), In( "</em>" ) ) == "ljubav"
                && WordInMarkup( markup, In( "class" ) + 2, In( "class" ) + 2 ) is null
                && WordInMarkup( markup, In( "<em>" ), In( "</p>" ) ) == "ljubav"
                && WordInMarkup( markup, In( "</p>" ), In( ", " ) ) == "друга"
                && WordInMarkup( markup, 0, In( "Prva" ) ) is null
                && WordInMarkup( markup, In( "em>" ) + 1, In( "em>" ) + 1 ) is null,
                "The word of a caret or selection in markup is a tag name, or the first selected word is missed" );
            // Issues #440 and #653: inline formatting is zero-width, while a line or paragraph break still separates words.
            const string styled = "<p>co<x:span xmlns:x='http://www.w3.org/1999/xhtml' class='style'><em>oper</em></x:span>ate<br/>later</p><p>next</p>";
            var formattedText = styled.IndexOf( "oper", StringComparison.Ordinal );
            var tagAttribute = styled.IndexOf( "class", StringComparison.Ordinal );
            var afterBreak = styled.IndexOf( "later", StringComparison.Ordinal );
            var afterParagraph = styled.IndexOf( "next", StringComparison.Ordinal );
            Assert.True( LocateInMarkup( styled, formattedText, formattedText + 4 ) == ( "cooperate", 3 )
                && LocateInMarkup( styled, tagAttribute, tagAttribute ) is null
                && LocateInMarkup( styled, afterBreak, afterBreak ) == ( "later", afterBreak )
                && LocateInMarkup( styled, afterParagraph, afterParagraph ) == ( "next", afterParagraph ),
                "Inline formatting split the visible word or a line or paragraph boundary disappeared" );
            // #440 and #653: a closing bracket in an attribute, processing instruction or comment is not visible text.
            const string hidden = "<?author before > instruction?><p title='before > attribute'><!-- before > comment -->visible.</p>";
            foreach ( var word in new[] { "instruction", "attribute", "comment" }

            )
            {
                var offset = hidden.IndexOf( word, StringComparison.Ordinal );
                Assert.True( WordInMarkup( hidden, offset, offset ) is null
                    && WordInMarkup( hidden, offset, hidden.Length ) == "visible", "The lookup included text hidden inside markup" );
            }

            // #440 and #653: comments and processing instructions contribute no characters to a visible word.
            const string interrupted = "<p>co<!-- editor note -->op<?review metadata?>erat&#101;</p><p><!--another note-->next</p>";
            var wordStart = interrupted.IndexOf( "co", StringComparison.Ordinal );
            var middle = interrupted.IndexOf( "erat", StringComparison.Ordinal );
            var instruction = interrupted.IndexOf( "metadata", StringComparison.Ordinal );
            var following = interrupted.IndexOf( "next", StringComparison.Ordinal );
            Assert.True( LocateInMarkup( interrupted, middle, middle ) == ( "cooperate", wordStart )
                && LocateInMarkup( interrupted, middle, middle + 3 ) == ( "cooperate", wordStart )
                && LocateInMarkup( interrupted, instruction, instruction ) is null
                && LocateInMarkup( interrupted, following, following ) == ( "next", following ),
                "Invisible nodes split a visible word, exposed markup or changed a source offset" );
            // #440 and #653: the internal subset of a document type is markup even after an internal closing bracket.
            const string declaration = "<!DOCTYPE html [<!ELEMENT html ANY><!-- ] > comment --><!ENTITY note 'not yet closed'";
            const string declared = "<!DOCTYPE html [<!ELEMENT html ANY><!-- ] > comment --><?author ] > instruction?><!ENTITY note 'hidden ] > content'>]><p>visible.</p>";
            var declarationWord = declared.IndexOf( "ENTITY", StringComparison.Ordinal );
            var visibleWord = declared.IndexOf( "visible", StringComparison.Ordinal );
            Assert.True( WordInMarkup( declared, declarationWord, declarationWord ) is null
                && LocateInMarkup( declared, 0, declared.Length ) == ( "visible", visibleWord )
                && WordInMarkup( declaration, 0, declaration.Length ) is null,
                "The lookup exposed document type declarations or lost the first real word after them" );
            // #440 and #653: the native source offsets may point into the spelling of a visible character.
            const string encoded = "<p>caf&eacute; &amp; na&#239;ve encore</p>";
            var named = encoded.IndexOf( "eacute", StringComparison.Ordinal );
            var numeric = encoded.IndexOf( "239", StringComparison.Ordinal );
            var afterReferences = encoded.IndexOf( "encore", StringComparison.Ordinal );
            Assert.True( WordInMarkup( encoded, named, named ) == "café"
                && WordInMarkup( encoded, numeric, numeric ) == "naïve"
                && WordInMarkup( encoded, numeric + 1, numeric ) == "naïve",
                "Lookup treated a character reference as source punctuation or part of its literal spelling" );
            // Issues #440 and #653: supplementary Unicode letters are whole word characters at native UTF-16 offsets.
            const string deseret = "\U00010400-\U00010429";
            const string deseretSource = "<p>&#x10400;-\U00010429</p>";
            var entityOffset = deseretSource.IndexOf( "10400", StringComparison.Ordinal );
            var supplementary = await Load( "supplementary", null, [ ( deseret, Text( "a Deseret entry" ) ) ] );
            Assert.True( LexicalLookup.WordAt( deseret, 1 ) == deseret
                && LexicalLookup.WordAt( deseret, 2 ) == deseret
                && WordInMarkup( deseretSource, entityOffset, entityOffset + 1 ) == deseret
                && Find( [ supplementary ], deseret, null, cancellationToken: TestContext.Current.CancellationToken ) is { Status: LexicalLookupStatus.Found, Matches: [ { Entry.Headword: deseret } ] },
                "A supplementary letter was split or rejected by lexical lookup" );
            // Issue #653 (source capability): a lookup retains the source location that supplies the word's language.
            Assert.True( LocateInMarkup( deseretSource, entityOffset, entityOffset + 1 ) == ( deseret, deseretSource.IndexOf( '&' ) )
                && LocateInMarkup( encoded, numeric, numeric ) == ( "naïve", encoded.IndexOf( "na&", StringComparison.Ordinal ) )
                && LocateInMarkup( encoded, afterReferences + 1, afterReferences + 1 ) == ( "encore", afterReferences ),
                "The lookup lost the source offset after decoding a character reference" );
            // Issues #440 and #653: CDATA is text, with literal angle brackets and ampersands rather than XML markup or references.
            const string cdata = "<p>&#160;<![CDATA[růže < květ &amp;]]> na&#239;ve</p>";
            var literalWord = cdata.IndexOf( "květ", StringComparison.Ordinal );
            var literalEntity = cdata.IndexOf( "amp", StringComparison.Ordinal );
            var followingWord = cdata.IndexOf( "na&", StringComparison.Ordinal );
            var delimiter = cdata.IndexOf( "CDATA", StringComparison.Ordinal );
            Assert.True( LocateInMarkup( cdata, literalWord, literalWord + 2 ) == ( "květ", literalWord )
                && WordInMarkup( cdata, literalEntity, literalEntity ) == "amp"
                && LocateInMarkup( cdata, followingWord + 1, followingWord + 1 ) == ( "naïve", followingWord )
                && WordInMarkup( cdata, delimiter, delimiter ) is null,
                "Lookup treated CDATA text as markup or decoded a literal reference" );
            // Issue #653: CDATA delimiters do not split a single word in the visible text.
            const string joinedCdata = "<p>co<![CDATA[oper]]>ate later.</p>";
            var insideCdata = joinedCdata.IndexOf( "oper", StringComparison.Ordinal );
            var afterCdata = joinedCdata.IndexOf( "ate", StringComparison.Ordinal );
            var afterWord = joinedCdata.IndexOf( "later", StringComparison.Ordinal );
            Assert.True( LocateInMarkup( joinedCdata, insideCdata, afterCdata + 1 ) == ( "cooperate", 3 )
                && LocateInMarkup( joinedCdata, afterCdata + 1, afterCdata + 1 ) == ( "cooperate", 3 )
                && LocateInMarkup( joinedCdata, afterWord + 1, afterWord + 1 ) == ( "later", afterWord )
                && WordInMarkup( joinedCdata, afterCdata - 1, afterCdata - 1 ) is null,
                "CDATA delimiters split a word, became selectable or shifted a following word" );
            // The same spelling is a different word in each language; only the dictionaries of the language answer.
            var serbian = Find( all, "sat", "sr-Latn-RS", cancellationToken: TestContext.Current.CancellationToken );
            var inEnglish = Find( all, "sat", "en-US", cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( serbian is { Status: LexicalLookupStatus.Found, Word: "sat", Matches: [ { Entry.Parts: [ { Text: "hour; clock" } ] } ] }
                && inEnglish.Matches is [ { Entry.Parts: [ { Text: "past tense of sit" } ] } ]
                && Find( all, "sat", null, cancellationToken: TestContext.Current.CancellationToken ).Matches.Length == 3
                && Find( all, "sat", "de", cancellationToken: TestContext.Current.CancellationToken ).Matches is [ { Dictionary.Language: null } ],
                "A word is not looked up in the dictionaries of its language, with the unassigned one as the fallback" );
            // Serbian is read in either script, and a listed form leads to its headword after an exact one would.
            Assert.True( Find( all, "љубав", "sr", cancellationToken: TestContext.Current.CancellationToken ).Matches is [ { Kind: LexicalMatchKind.Transliterated, Entry.Headword: "ljubav" } ]
                && Find( all, "knjiga", "sr-Latn", cancellationToken: TestContext.Current.CancellationToken ).Matches is [ { Kind: LexicalMatchKind.Transliterated, Entry.Headword: "књига", Dictionary.Language: "sr-Cyrl" } ]
                && Find( all, "БЕОГРАД", "sr-Cyrl", cancellationToken: TestContext.Current.CancellationToken ).Matches is [ { Entry.Headword: "Beograd" } ]
                && Find( all, "sati", "sr", cancellationToken: TestContext.Current.CancellationToken ).Matches is [ { Kind: LexicalMatchKind.Inflected, Entry.Headword: "sat" } ]
                && Find( [ english ], "љубав", "en", cancellationToken: TestContext.Current.CancellationToken ).Status == LexicalLookupStatus.NotFound,
                "A Serbian word is not found in the other script, or another language is transliterated" );
            Assert.True( Find( all, "zzz", "sr", cancellationToken: TestContext.Current.CancellationToken ) is { Status: LexicalLookupStatus.NotFound, Matches.IsEmpty: true }
                && Find( [ english ], "sat", "sr", cancellationToken: TestContext.Current.CancellationToken ).Status == LexicalLookupStatus.NoDictionary
                && Find( [], "sat", null, cancellationToken: TestContext.Current.CancellationToken ).Status == LexicalLookupStatus.NoDictionary
                && Find( all, " — ", "sr", cancellationToken: TestContext.Current.CancellationToken ).Status == LexicalLookupStatus.NoWord
                && Find( all, "  sat ", "en", cancellationToken: TestContext.Current.CancellationToken ) is { Status: LexicalLookupStatus.Found, Word: "sat" },
                "A missing word, a missing dictionary and a missing word to look up are not told apart" );
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            Assert.True( await Refuses<OperationCanceledException>( () => Task.FromResult( Find( all, "sat", "sr", cancelled.Token ) ) ), "A cancelled lookup was not stopped" );
            // #440 "Optional explicit online lookup": the address carries only the word, in the edition of its language;
            // an unusable language tag falls back to the default edition and no word gives no address.
            Assert.True( OnlineLexicalLookup.Address( " реч ", "sr-Cyrl" )?.AbsoluteUri == "https://sr.wiktionary.org/wiki/%D1%80%D0%B5%D1%87"
                && OnlineLexicalLookup.Address( "river bank", null )?.AbsoluteUri == "https://en.wiktionary.org/wiki/river%20bank"
                && OnlineLexicalLookup.Address( "a/b?c", "x.evil/" )?.AbsoluteUri == "https://en.wiktionary.org/wiki/a%2Fb%3Fc"
                && OnlineLexicalLookup.Address( "  ", "en" ) is null
                && OnlineLexicalLookup.Address( null, "en" ) is null,
                "The online address is not the escaped word in the edition of its language" );
            return;
            Task<StarDictDictionary> Load( string name, string? language, ( string Headword, byte[] Article )[] entries, ( string Form, int Index )[]? forms = null ) => ReadDictionaryAsync( WriteStarDict( folder, name, entries, forms: forms ), language, CancellationToken.None );
            string? At( string fragment, int inside = 1 ) => LexicalLookup.WordAt( sentence, sentence.IndexOf( fragment, StringComparison.Ordinal ) + inside );
            int In( string fragment ) => markup.IndexOf( fragment, StringComparison.Ordinal );
        } );
    }

    // #440 and #653: a cached dictionary can lose its data file while other providers are still available.
    [ Fact( DisplayName = "Article read failures preserve other answers and do not become a missing word" ) ]
    public async Task ArticleFailures()
    {
        await InLexiconFolder( async folder =>
        {
            var badPath = WriteStarDict( folder, "unreadable", [ ( "bank", Text( "a definition" ) ) ] );
            var goodPath = WriteStarDict( folder, "available", [ ( "bank", Text( "a financial institution" ) ) ] );
            var bad = await ReadDictionaryAsync( badPath, "en", cancellationToken: TestContext.Current.CancellationToken );
            var good = await ReadDictionaryAsync( goodPath, "en", cancellationToken: TestContext.Current.CancellationToken );
            await File.WriteAllBytesAsync( Path.ChangeExtension( badPath, ".dict" ), [], CancellationToken.None );
            var partial = Find( [ bad, good ], "bank", "en", cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( partial is { Status: LexicalLookupStatus.Found, Matches: [ { Dictionary.Name: "available dictionary" } ], Failures: [ { Reason: "The StarDict file unreadable.dict is damaged." } ] }
                && partial.Failures[ 0 ].Dictionary == bad.Info,
                "A truncated article hid an answer from another dictionary or appeared as an answer" );
            File.Delete( Path.ChangeExtension( badPath, ".dict" ) );
            AssertIncompleteLookup( bad, "bank", "The StarDict file unreadable.dict is missing." );
        } );
    }

    // #440 and #653: typed article fields must fit their indexed extent, even when the index itself is valid.
    [ Fact( DisplayName = "Damaged StarDict binary fields become localized lookup failures" ) ]
    public async Task DamagedBinaryFields()
    {
        await InLexiconFolder( async folder =>
        {
            var path = WriteStarDict( folder, "typed-fields", [ ( "short", [ .. "W\0\0"u8 ] ), ( "overrun", [ .. "W\0\0\0\u0004\u0001"u8 ] ), ( "valid", [ .. "mordinary\0"u8 ] ) ], sequence: null );
            var dictionary = await ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken );
            foreach ( var word in new[] { "short", "overrun" }

            )
            {
                AssertIncompleteLookup( dictionary, word, "The StarDict file typed-fields.dict is damaged." );
            }

            Assert.True( Find( [ dictionary ], "valid", "en", cancellationToken: TestContext.Current.CancellationToken ) is { Matches: [ { Entry.Parts: [ { Text: "ordinary" } ] } ], Failures.IsEmpty: true },
                "A damaged article blocked later independent lookups" );
        } );
    }

    // #653 and #440: verify the native dialog's query and source choices in the package without a desktop.
    [ Fact( DisplayName = "Dictionary queries preserve edited text, article attribution and the path of an unavailable source" ) ]
    public async Task DictionaryPresentation()
    {
        await InLexiconFolder( LookupPresentation );
    }

    // #440 and #653: the package owns the lookup loop without a desktop, a browser or an editor.
    [ Fact( DisplayName = "The lookup keeps the edited query and opens only the explicitly requested word" ) ]
    public async Task LookupLoop()
    {
        await InLexiconFolder( LookupActions );
    }

    // #653, #440: stale removal used to delete a replacement at the same path or claim success
    // for an absent source. The refreshed dialog must display the new assignment instead.
    [ Fact( DisplayName = "Removing a dictionary requires the displayed path and language to still match" ) ]
    public async Task RemovalIdentity()
    {
        await InLexiconFolder( StaleRemoval );
    }

    // #653: a change of draft during index decoding must prevent the later preference write.
    [ Fact( DisplayName = "An import for a superseded source leaves no dictionary or status behind" ) ]
    public async Task SupersededSource()
    {
        await InLexiconFolder( SupersededImport );
    }

    [ Fact( DisplayName = "Shared dictionary edits keep concurrent additions and refuse a different language" ) ]
    public async Task SharedEdits()
    {
        await InLexiconFolder( SharedLibrary );
    }

    [ Fact( DisplayName = "Import respects the dictionary assignment displayed before opening the file picker" ) ]
    public async Task ConcurrentAssignment()
    {
        await InLexiconFolder( ConcurrentImport );
    }

    // #653 and #440. A cold read can finish after the reader re-imports or removes the same file.
    [ Fact( DisplayName = "A delayed dictionary load respects the latest import even with the same file and language" ) ]
    public async Task ColdRead()
    {
        await InLexiconFolder( LateDictionaryRead );
    }

    // #653 and #440 (08b08fcf). Import and removal must respect newer articles even when the saved settings match.
    [ Fact( DisplayName = "A second import of the same path and language keeps its newer articles" ) ]
    public async Task SamePathReimport()
    {
        await InLexiconFolder( ConcurrentReimport );
    }

    [ Fact( DisplayName = "Dialog removal respects a reimport while allowing removal of another dictionary" ) ]
    public async Task RemovalAfterReimport()
    {
        await InLexiconFolder( ReplacedChoice );
    }

    // #653 and #440: package upgrades must keep existing dictionaries in order, including unavailable paths.
    [ Fact( DisplayName = "Saved dictionary paths keep their first language across upgrades" ) ]
    public async Task SavedLanguages()
    {
        await InLexiconFolder( SavedSources );
    }

    [ Fact( DisplayName = "StarDict articles retain words and literal text without leaking markup attributes" ) ]
    public async Task LiteralArticleText()
    {
        await InLexiconFolder( ArticleText );
    }

    // #653 and #521: moving the backend into a package must ship both Serbian
    // satellite catalogs as well as the neutral dictionary diagnostics.
    [ Fact( DisplayName = "The dictionary package serves its Serbian Latin and Cyrillic diagnostics" ) ]
    public async Task LocalizedDiagnostics()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            await CheckDictionaryLocale( "sr-Latn", "Potraži reč u rečniku", "Izaberite .ifo datoteku StarDict rečnika." );
            await CheckDictionaryLocale( "sr-Cyrl", "Потражи реч у речнику", "Изаберите .ifo датотеку StarDict речника." );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // #653 and #667: the view must work with only its module layout, without the application resource dictionary.
    [ AvaloniaFact( DisplayName = "The standalone dictionary view uses the installed language and disables removal without a selection" ) ]
    public void StandaloneDictionaryView()
    {
        UseModuleStyles();
        using var view = new DictionaryLookupView( new( "river", "en", new( [], [] ) ) );
        Assert.True( view.Title == DictionaryUiText.DictionaryLookupCommandTitle );
        Assert.True( view.Names.Find( "DictionaryLookupWord" ) is TextBox { Text: "river" } );
        Assert.True( view.Names.Find( "DictionaryLookupLanguage" ) is TextBox { Text: "en" } );
        Assert.True( view.Names.Find( "DictionaryLookupRemove" ) is Button { IsEnabled: false } );
    }

    private static byte[] Text( string text ) => Encoding.UTF8.GetBytes( text );

    private static byte[] Joined( params byte[][] parts ) => [ .. parts.SelectMany( part => part ) ];

    private static async Task CheckDictionaryLocale( string locale, string title, string diagnostic )
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( locale );
        Assert.True( DictionaryUiText.DictionaryLookupCommandTitle == title );
        Assert.True( await Refuses<InvalidDataException>( () => ReadDictionaryAsync( "wrong.idx", null, cancellationToken: TestContext.Current.CancellationToken ), diagnostic ) );
    }

    private static Task<StarDictDictionary> ReadDictionaryAsync( string path, string? language, CancellationToken cancellationToken = default ) => StarDictDictionary.LoadAsync( path, language, tag => tag, cancellationToken );

    private static LexicalLookupResult Find( ILexicalDictionary[] dictionaries, string word, string? language, CancellationToken cancellationToken = default ) => LexicalLookup.Find( dictionaries, word, language, OtherScript, cancellationToken );

    private sealed class MemorySourceStore : ILexicalDictionarySourceStore
    {
        internal bool AcceptsWrites { get; set; }
        public IReadOnlyList<LexicalDictionarySource> Current { get; private set; } = [];

        public bool TryWrite( LexicalDictionarySource[] sources )
        {
            if ( !AcceptsWrites )
                return false;
            Current = sources;
            return true;
        }
    }

    // Issue #440: the word and its place as LexicalLookup.LocateWord gives them to the dictionary commands. Issue #611 removed two
    // shorter forms of it from the application, which only these checks called.
    private static string? WordInMarkup( string source, int anchor, int active ) => LexicalLookup.LocateWord( source, anchor, active, TestContext.Current.CancellationToken )?.Word;

    private static ( string Word, int SourceOffset )? LocateInMarkup( string source, int anchor, int active ) =>
        LexicalLookup.LocateWord( source, anchor, active, TestContext.Current.CancellationToken ) is { } word ? ( word.Word, word.Start ) : null;

    // Only these inputs need a second spelling in the fixture. The application
    // supplies Core's SerbianScript, exercised together with lookup by the GUI suite.
    private static string? OtherScript( string word ) => word switch
    {
        "љубав" => "ljubav",
        "knjiga" => "књига",
        "БЕОГРАД" => "BEOGRAD",
        _ => null
    };
}
