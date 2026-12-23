using System.Collections.Immutable;

namespace Vipl.BookProof.Lexicon;

/// <summary>
/// The dictionary forms that a written word may be a regular form of (#440). A dictionary often lists headwords only, while a text mostly has their
/// other forms. The rules propose by the ending of the word and may propose freely, because a proposal counts only when the dictionary has it as a
/// headword. Irregular forms, such as "went" or "ljudi", are left to the dictionaries.
/// </summary>
internal static class WordForms
{
    /// <summary>The endings of written forms and, for each group, the endings the dictionary form has in their place. The longest are tried first.</summary>
    private static readonly ImmutableArray<( string Written, string Listed )> SerbianEndings = Endings(
        // Nouns: grad, muž, stvar · reka · selo · polje · ime, dete
        ( "a u om em e i ima ovi ove ova ovima evi eve eva evima", "" ),
        ( "e i u o om ama", "a" ),
        ( "a u om ima", "o" ),
        ( "a u em ima", "e" ),
        ( "ena enu enom enima eta etu etom", "e" ),
        // Adjectives: dobar · srpski · noviji, lepši
        ( "o og oga eg ega ome emu im ih oj", "" ),
        ( "a o e u og oga eg ega om ome em emu im ih ima oj", "i" ),
        ( "iji ija ije iju ijeg ijem ijih ijim ijoj ši ša še šu šeg šem ših šim šoj", "" ),
        // Verbs: čitati · raditi, videti · kupovati, pokazivati · pisati, tresti · piti · krenuti
        ( "am aš a amo ate aju aj ajmo ajte ao ala alo ali ale an ana ano ani ane ajući avši", "ati" ),
        ( "im iš i imo ite e io ila ilo ili ile eći ivši en ena eno eni ene", "iti eti" ),
        ( "eo ela elo eli ele evši", "eti" ),
        ( "ujem uješ uje ujemo ujete uju uj ujmo ujte ujući", "ovati ivati evati" ),
        ( "em eš e emo ete u i imo ite ući", "ati ti" ),
        ( "jem ješ je jemo jete ju j jmo jte jući ao o la lo li le", "ti" ),
        ( "nem neš ne nemo nete nu ni nimo nite nuo nula nulo nuli nule nuvši", "nuti" ) );

    private static readonly ImmutableArray<( string Written, string Listed )> EnglishEndings = Endings(
        ( "'s ’s s es ed er est ing", "" ),
        ( "es ed er est ing", "e" ),
        ( "ies ied ier iest", "y" ),
        ( "ies ied ying", "ie" ),
        ( "ves", "f fe" ) );

    /// <summary>The consonants that Serbian softens before an ending, each written pair as soft and hard: junače – junak, reci – reka, pišem – pisati.</summary>
    private static readonly string[] Softened = [ "čk", "čc", "žg", "žz", "šh", "šs", "ck", "zg", "sh", "ćt", "đd" ];

    private static readonly string[] Digraphs = [ "lj", "nj", "dž" ];

    private const string Superlative = "naj";

    /// <summary>A longer run of letters, such as encoded data in a page, is no word with an ending.</summary>
    private const int LongestWord = 100;

    /// <summary>The forms to look for, the most specific ending first. Serbian is read and proposed in its Latin script; other languages have no rules.</summary>
    public static IEnumerable<string> Proposals( string word, string? language ) => language switch
    {
        _ when word.Length > LongestWord => [],
        LexicalLookup.Serbian => Serbian( word.ToLowerInvariant() ),
        "en" => Propose( word.ToLowerInvariant(), EnglishEndings, EnglishStem ),
        _ => []
    };

    private static IEnumerable<string> Serbian( string word ) =>
        word.StartsWith( Superlative, StringComparison.Ordinal ) ? SerbianForms( word ).Concat( SerbianForms( word[ Superlative.Length .. ] ) ) : SerbianForms( word );

    private static ImmutableArray<( string Written, string Listed )> Endings( params ( string Written, string Listed )[] groups ) =>
    [
        .. groups
            .SelectMany( group => group.Written.Split( ' ' ).SelectMany( written => group.Listed.Split( ' ' ).Select( listed => ( written, listed ) ) ) )
            .OrderByDescending( pair => pair.written.Length )
    ];

    private static IEnumerable<string> Propose( string word, ImmutableArray<( string Written, string Listed )> endings, Func<string, string, IEnumerable<string>> spell ) => endings
        .Where( ending => word.Length > ending.Written.Length && word.EndsWith( ending.Written, StringComparison.Ordinal ) )
        .SelectMany( ending => spell( word[ .. ^ ending.Written.Length ], ending.Listed ) )
        .Where( form => form.Length > 1 && form != word )
        .Distinct( StringComparer.Ordinal );

    /// <summary>English doubles a consonant before an ending: stopped – stop.</summary>
    private static IEnumerable<string> EnglishStem( string stem, string ending ) =>
        ending.Length == 0 && stem.Length > 2 && stem[ ^ 1 ] == stem[ ^ 2 ] ? [ stem, stem[ .. ^ 1 ] ] : [ stem + ending ];

    private static IEnumerable<string> SerbianForms( string word )
    {
        var forms = Propose( word, SerbianEndings, SerbianStem );
        // The plural of the second case opens a cluster: devojaka – devojka, stakala – staklo.
        if ( !word.EndsWith( 'a' ) || LastLetter( word[ .. ^ 1 ] ) is var last && ( last < 2 || word[ last - 1 ] != 'a' ) )
            return forms;
        var closed = word[ .. ( last - 1 ) ] + word[ last .. ^ 1 ];
        return forms.Concat( [ closed + 'a', closed + 'o' ] );
    }

    /// <summary>
    /// The stem with its ending as written, and with the sound changes undone that the written ending brought. One letter is no stem: "su" (they are) is
    /// no form of "so" (salt).
    /// </summary>
    private static IEnumerable<string> SerbianStem( string stem, string ending )
    {
        if ( stem.Length < 2 )
            return [];
        var stems = Softened
            .Where( pair => stem[ ^ 1 ] == pair[ 0 ] )
            .Select( pair => stem[ .. ^ 1 ] + pair[ 1 ] )
            .Prepend( stem );
        return ending.Length > 0 ? stems.Select( hard => hard + ending ) : stems.SelectMany( Closed );
    }

    /// <summary>
    /// A headword without an ending: grad. An "a" may stand before its last consonant (dobra – dobar), and a last "l" is an "o" (bela – beo, orla – orao)
    /// or gone after another "o" (stola – sto).
    /// </summary>
    private static IEnumerable<string> Closed( string stem )
    {
        var last = LastLetter( stem );
        string[] forms = [ stem, stem[ .. last ] + 'a' + stem[ last .. ] ];
        foreach ( var form in forms )
        {
            yield return form;
            if ( form is [ .., var before, 'l' ] )
            {
                yield return form[ .. ^ 1 ] + ( before == 'o' ? "" : "o" );
            }
        }
    }

    /// <summary>Where the last letter of a text begins; Serbian writes three of its consonants with two characters.</summary>
    private static int LastLetter( string text ) => text.Length - ( Digraphs.Any( pair => text.EndsWith( pair, StringComparison.Ordinal ) ) ? 2 : 1 );
}
