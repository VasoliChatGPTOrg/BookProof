using Vipl.BookProof.Typography;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

// Issue #440 ("lemma/inflection (Serbian Latin/Cyrillic and English)"). Most words of a text are not written as headwords, and many dictionaries list none
// of their forms. StarDictFiles and UnicodeLookup check the forms that a dictionary does list.
public sealed partial class LexiconChecks
{
    private static readonly ( string Headword, string Forms )[] SerbianWords =
    [
        // Nouns, with a second plural stem, a vowel that comes and goes, softened consonants and an "l" that is "o" at the end of a word.
        ( "grad", "grada gradu gradom grade gradovi gradova gradove gradovima" ),
        ( "muž", "muža mužem muževi muževima" ),
        ( "pas", "psa psu psi pasa" ),
        ( "momak", "momka momče momci momke momaka momcima" ),
        ( "orao", "orla orlu orlovi" ),
        ( "sto", "stola stolu stolovi" ),
        ( "posao", "posla poslom poslovi" ),
        ( "stvar", "stvari stvarima" ),
        ( "misao", "misli mislima" ),
        ( "reka", "reke reci reku reko rekom rekama" ),
        ( "knjiga", "knjizi knjigu knjigama" ),
        ( "svrha", "svrsi svrhe" ),
        ( "devojka", "devojci devojaka devojkama" ),
        ( "zemlja", "zemlji zemalja zemljama" ),
        ( "selo", "sela selu selom selima" ),
        ( "staklo", "stakla stakala staklima" ),
        ( "polje", "polja poljem poljima" ),
        ( "ime", "imena imenom imenima" ),
        ( "dete", "deteta detetom" ),
        // Adjectives with their degrees.
        ( "dobar", "dobra dobrog dobrom dobri dobrih" ),
        ( "beo", "bela belog belih" ),
        ( "topao", "topla toplog toplim" ),
        ( "srpski", "srpska srpskog srpskom srpske" ),
        ( "nov", "nova novog noviji novijem najnoviji" ),
        ( "lep", "lepa lepoj lepši najlepši" ),
        ( "mlad", "mladi mlađi najmlađi" ),
        ( "brz", "brže brži" ),
        ( "tih", "tiha tiši" ),
        // Verbs.
        ( "čitati", "čitam čita čitaju čitao čitala čitaj čitan čitajući" ),
        ( "raditi", "radim radiš rade radio radila radeći" ),
        ( "videti", "vidim vidi video videla videvši" ),
        ( "nositi", "nosim nošena" ),
        ( "kupovati", "kupujem kupuje kupovao kupujući" ),
        ( "pokazivati", "pokazujem pokazuju" ),
        ( "pisati", "pišem piše pisao pišući" ),
        ( "plakati", "plačem plače" ),
        ( "kazati", "kažem kažu" ),
        ( "tresti", "tresem tresla tresući" ),
        ( "piti", "pijem pije pio pila" ),
        ( "krenuti", "krenem krenuo krenula" )
    ];

    private static readonly ( string Headword, string Forms )[] EnglishWords =
    [
        ( "river", "rivers river's river’s" ),
        ( "house", "houses housed housing" ),
        ( "box", "boxes" ),
        ( "story", "stories" ),
        ( "wolf", "wolves" ),
        ( "knife", "knives" ),
        ( "stop", "stops stopped stopping" ),
        ( "like", "likes liked liking" ),
        ( "try", "tries tried trying" ),
        ( "lie", "lies lied lying" ),
        ( "happy", "happier happiest" ),
        ( "big", "bigger biggest" ),
        ( "large", "larger largest" ),
        ( "read", "reads reading" )
    ];

    [ Fact( DisplayName = "A dictionary that lists no forms answers the regular forms of its Serbian headwords, whatever script either of them is in" ) ]
    public Task SerbianForms() => InLexiconFolder( async folder =>
    {
        var latin = await LoadHeadwords( folder, "latin", "sr-Latn", SerbianWords.Select( word => word.Headword ) );
        var cyrillic = await LoadHeadwords( folder, "cyrillic", "sr-Cyrl", SerbianWords.Select( word => Cyrillic( word.Headword ) ) );
        CheckForms( latin, "sr", SerbianWords );
        CheckForms( latin, "sr-Cyrl", SerbianWords.Select( word => ( word.Headword, Cyrillic( word.Forms ) ) ) );
        CheckForms( cyrillic, "sr", SerbianWords.Select( word => ( Cyrillic( word.Headword ), word.Forms ) ) );
        CheckForms( cyrillic, "sr", SerbianWords.Select( word => ( Cyrillic( word.Headword ), Cyrillic( word.Forms ) ) ) );
        // A sentence begins with a capital letter.
        Assert.Equal( [ ( "reka", LexicalMatchKind.Inflected ) ], Answers( latin, "Рекама", "sr" ) );
    } );

    [ Fact( DisplayName = "A dictionary that lists no forms answers the regular forms of its English headwords" ) ]
    public Task EnglishForms() => InLexiconFolder( async folder =>
        CheckForms( await LoadHeadwords( folder, "english", "en", EnglishWords.Select( word => word.Headword ) ), "en-GB", EnglishWords ) );

    [ Fact( DisplayName = "A regular form stands back behind the word itself, and a word of no headword or of another language stays missing" ) ]
    public Task FormOrder() => InLexiconFolder( async folder =>
    {
        // The Serbian "kosa" is a word of its own (hair, a scythe) and a form of "kos" (a blackbird).
        var serbian = await LoadHeadwords( folder, "serbian", "sr", [ "kos", "kosa", "reka", "so" ] );
        Assert.Equal( [ ( "kosa", LexicalMatchKind.Exact ) ], Answers( serbian, "kosa", "sr" ) );
        Assert.Equal( [ ( "kosa", LexicalMatchKind.Transliterated ) ], Answers( serbian, "коса", "sr" ) );
        // Two headwords can have the same form.
        Assert.Equal( [ ( "kos", LexicalMatchKind.Inflected ), ( "kosa", LexicalMatchKind.Inflected ) ], Answers( serbian, "kosom", "sr" ).Order() );
        string[] missing = [ "su", "la", "a", "gora", "najbolji", new( 'a', 70_000 ) ];
        Assert.All( missing, word => Assert.Empty( Answers( serbian, word, "sr" ) ) );
        var german = await LoadHeadwords( folder, "german", "de", [ "Haus", "reka" ] );
        Assert.Empty( Answers( german, "Hauses", "de" ) );
        Assert.Empty( Answers( german, "rekama", "de" ) );
    } );

    private static string Cyrillic( string words ) => string.Join( ' ', words.Split( ' ' ).Select( word => SerbianScript.OtherScript( word )! ) );

    private static async Task<ILexicalDictionary> LoadHeadwords( string folder, string name, string language, IEnumerable<string> headwords ) =>
        await ReadDictionaryAsync( DictionaryFiles.Write( folder, name, [ .. headwords.Select( word => ( word, "the article of " + word ) ) ] ), language,
            cancellationToken: TestContext.Current.CancellationToken );

    private static ( string Headword, LexicalMatchKind Kind )[] Answers( ILexicalDictionary dictionary, string word, string language ) =>
        [ .. LexicalLookup.Find( [ dictionary ], word, language, SerbianScript.OtherScript, TestContext.Current.CancellationToken ).Matches.Select( match => ( match.Entry.Headword, match.Kind ) ) ];

    /// <summary>The dictionary holds all the headwords at once, so a form that led to another one as well is a difference too.</summary>
    private static void CheckForms( ILexicalDictionary dictionary, string language, IEnumerable<( string Headword, string Forms )> words ) => Assert.Empty( words
        .SelectMany( word => word.Forms.Split( ' ' ).Select( form => ( word.Headword, Form: form, Found: Answers( dictionary, form, language ) ) ) )
        .Where( word => !word.Found.SequenceEqual( [ ( word.Headword, LexicalMatchKind.Inflected ) ] ) )
        .Select( word => $"{word.Form} → {string.Join( ", ", word.Found )} instead of {word.Headword}" ) );
}
