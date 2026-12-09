using System.Globalization;
using System.Text;
using LetterOptions = System.Globalization.CompareOptions;

namespace Vipl.BookProof.Core;

/// <summary>
/// The order of the terms of a printed index (#595), per script and language. Terms are grouped by the script of their
/// first letter: terms without a letter first, then the script the index language is written in, then the other scripts
/// (in a Serbian index, its other script comes first among them).
/// Each group is ordered, case aside, by the collation of one language: the index language where it is written in that
/// script, otherwise the first language a term of the group states in it. Serbian is written in two scripts, so a Serbian
/// index orders its Latin terms by the Latin alphabet (c, č, ć, d, dž, đ, … l, lj, … n, nj) and its Cyrillic terms by the
/// Cyrillic one, whichever script the index states. Equal terms of one group keep the exact text as their order.
/// Each term stands under the first letter of its alphabet (<see cref="Letters"/>): a letter the collation of its group
/// tells apart from its base letter keeps its mark (Serbian Č, Ć, Đ), one it does not is its base letter (English C for
/// Č), and the Serbian Latin digraphs Dž, Lj and Nj are one letter each.
/// </summary>
internal sealed class PrintIndexCollation
{
    private const string SerbianLanguage = "sr", SerbianLatin = "sr-Latn", SerbianCyrillic = "sr-Cyrl", LatinSubtag = "-Latn";

    /// <summary>The letters of the Serbian Latin alphabet written with two characters, in lower case.</summary>
    private static readonly string[] SerbianDigraphs = [ "dž", "lj", "nj" ];

    /// <summary>How a first letter is compared with its base letter: case and marks aside, so only a letter the alphabet tells apart differs.</summary>
    private const LetterOptions LetterComparison = LetterOptions.IgnoreCase | LetterOptions.IgnoreNonSpace;

    /// <summary>The scripts a group of terms can have, in the order of the groups after the index language's own script.</summary>
    private enum Script
    {
        None, Latin, Greek, Cyrillic, Other
    }

    private readonly CultureInfo _index;
    private readonly Script _indexScript;
    private readonly Dictionary<Script, Group> _groups = [];

    /// <summary>The collation a group of one script is ordered by, and its comparer of terms, case aside.</summary>
    private readonly record struct Group( CultureInfo Culture, StringComparer Terms );

    /// <param name="language">The language of the index: the language its section states or inherits, otherwise the book's language; null or unknown sorts invariantly.</param>
    internal PrintIndexCollation( string? language )
    {
        _index = SourceIndex.Culture( language );
        _indexScript = IsSerbian( _index ) ? _index.Name.Contains( LatinSubtag, StringComparison.OrdinalIgnoreCase ) ? Script.Latin : Script.Cyrillic : Of( _index.NativeName );
    }

    /// <summary>The items in index order; the term and the stated language of each are read with the given selectors.</summary>
    internal IEnumerable<T> Sorted<T>( IEnumerable<T> items, Func<T, string> term, Func<T, string?> language )
    {
        var listed = items.ToArray();
        foreach ( var item in listed )
        {
            var script = Of( term( item ) );
            if ( !_groups.ContainsKey( script ) )
            {
                var stated = listed.Where( other => Of( term( other ) ) == script ).Select( language );
                var culture = GroupCulture( script, stated );
                _groups[ script ] = new( culture, StringComparer.Create( culture, ignoreCase: true ) );
            }
        }

        return listed
            .OrderBy( item => Rank( Of( term( item ) ) ) )
            .ThenBy( item => term( item ), Comparer<string>.Create( ( left, right ) => _groups[ Of( left ) ].Terms.Compare( left, right ) ) )
            .ThenBy( item => term( item ), StringComparer.Ordinal );
    }

    /// <summary>Whether two terms sorted by <see cref="Sorted{T}"/> are one term of the index.</summary>
    internal bool SameTerm( string left, string right ) =>
        Of( left ) == Of( right ) && _groups.TryGetValue( Of( left ), out var group ) && group.Terms.Compare( left, right ) == 0;

    /// <summary>
    /// The letter each of the terms, in the order of <see cref="Sorted{T}"/>, is listed under, in upper case, or null for a
    /// term without a letter. Neighbouring terms whose first letters the collation of their group does not tell apart, case
    /// and marks aside, share one letter: the plainest of their letters without marks.
    /// </summary>
    internal ImmutableArray<string?> Letters( IEnumerable<string> sortedTerms )
    {
        var firsts = sortedTerms.Select( First ).ToArray();
        var letters = new string?[ firsts.Length ];
        var start = 0;
        for ( var position = 1; position <= firsts.Length; position ++ )
        {
            if ( position < firsts.Length && SameLetter( firsts[ start ], firsts[ position ] ) )
                continue;

            Array.Fill( letters, Heading( firsts[ start .. position ] ), start, position - start );
            start = position;
        }

        return [ .. letters ];

        static bool SameLetter( FirstLetter? left, FirstLetter? right ) =>
            left is not null && right is not null && left.Script == right.Script && left.Culture.CompareInfo.Compare( left.Letter, right.Letter, LetterComparison ) == 0;

        // The plainest letter of a run, its first character in upper case, so that a digraph reads Lj.
        static string? Heading( FirstLetter?[] run )
        {
            if ( run is not [ { } first, .. ] )
                return null;

            var plainest = run.OfType<FirstLetter>().Select( letter => letter.Bare ).Min( StringComparer.Ordinal )!;
            return char.ToUpper( plainest[ 0 ], first.Culture ) + plainest[ 1 .. ].ToLower( first.Culture );
        }
    }

    /// <summary>The first letter of a term as its alphabet has it, with that letter without marks and the collation of its group; null for a term without a letter.</summary>
    private FirstLetter? First( string term )
    {
        var text = term.Normalize( NormalizationForm.FormC );
        var start = FirstLetterAt( text );
        var script = Of( text );
        if ( start < 0 || !_groups.TryGetValue( script, out var group ) )
            return null;

        var culture = group.Culture;
        var digraph = IsSerbian( culture ) && script == Script.Latin
            ? SerbianDigraphs.FirstOrDefault( candidate => text.AsSpan( start ).StartsWith( candidate, StringComparison.OrdinalIgnoreCase ) )
            : null;
        if ( digraph is not null )
            return new( script, culture, digraph, digraph );

        var letter = text[ start ].ToString();
        var bare = letter.Normalize( NormalizationForm.FormD )[ .. 1 ];
        return new( script, culture, letter, culture.CompareInfo.Compare( letter, bare, LetterComparison ) == 0 ? bare : letter );
    }

    /// <summary>The first letter of a term, with the script and collation of its group and the letter as its heading writes it before upper case.</summary>
    private sealed record FirstLetter( Script Script, CultureInfo Culture, string Letter, string Bare );

    /// <summary>Where a script's group stands: terms without a letter first, then the index language's script, then Serbian's other script in a Serbian index, then the others in their own order.</summary>
    private int Rank( Script script ) => script == Script.None ? 0
        : script == _indexScript ? 1
        : IsSerbian( _index ) && script is Script.Latin or Script.Cyrillic ? 2
        : 3 + ( int ) script;

    /// <summary>The collation a group of one script is ordered by.</summary>
    private CultureInfo GroupCulture( Script script, IEnumerable<string?> languages )
    {
        if ( IsSerbian( _index ) && script is Script.Latin or Script.Cyrillic )
            return CultureInfo.GetCultureInfo( script == Script.Latin ? SerbianLatin : SerbianCyrillic );

        if ( script == _indexScript || script == Script.None )
            return _index;

        return languages
            .Where( language => !string.IsNullOrWhiteSpace( language ) )
            .Select( SourceIndex.Culture )
            .FirstOrDefault( culture => IsSerbian( culture ) && script is Script.Latin or Script.Cyrillic || Of( culture.NativeName ) == script ) is { } stated
            ? IsSerbian( stated ) ? CultureInfo.GetCultureInfo( script == Script.Latin ? SerbianLatin : SerbianCyrillic ) : stated
            : CultureInfo.InvariantCulture;
    }

    private static bool IsSerbian( CultureInfo culture ) => culture.TwoLetterISOLanguageName == SerbianLanguage;

    /// <summary>The position of the first letter of a text, or -1 where it has none.</summary>
    private static int FirstLetterAt( string text ) => Array.FindIndex( text.ToCharArray(), char.IsLetter );

    /// <summary>The script of the first letter of a text.</summary>
    private static Script Of( string text )
    {
        var start = FirstLetterAt( text );
        if ( start < 0 )
            return Script.None;

        return text[ start ] switch
        {
            <= 'ɏ' or >= 'Ḁ' and <= 'ỿ' => Script.Latin,
            >= 'Ͱ' and <= 'Ͽ' or >= 'ἀ' and <= '῿' => Script.Greek,
            >= 'Ѐ' and <= 'ԯ' or >= 'ⷠ' and <= 'ⷿ' or >= 'Ꙁ' and <= 'ꚟ' => Script.Cyrillic,
            _ => Script.Other
        };
    }
}
