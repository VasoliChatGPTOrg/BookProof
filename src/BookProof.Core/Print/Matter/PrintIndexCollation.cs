using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>
/// The order of the terms of a printed index (#595), per script and language. Terms are grouped by the script of their
/// first letter: terms without a letter first, then the script the index language is written in, then the other scripts
/// (in a Serbian index, its other script comes first among them).
/// Each group is ordered, case aside, by the collation of one language: the index language where it is written in that
/// script, otherwise the first language a term of the group states in it. Serbian is written in two scripts, so a Serbian
/// index orders its Latin terms by the Latin alphabet (c, č, ć, d, dž, đ, … l, lj, … n, nj) and its Cyrillic terms by the
/// Cyrillic one, whichever script the index states. Equal terms of one group keep the exact text as their order.
/// </summary>
internal sealed class PrintIndexCollation
{
    private const string SerbianLanguage = "sr", SerbianLatin = "sr-Latn", SerbianCyrillic = "sr-Cyrl", LatinSubtag = "-Latn";

    /// <summary>The scripts a group of terms can have, in the order of the groups after the index language's own script.</summary>
    private enum Script
    {
        None, Latin, Greek, Cyrillic, Other
    }

    private readonly CultureInfo _index;
    private readonly Script _indexScript;
    private readonly Dictionary<Script, StringComparer> _groups = [];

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
                _groups[ script ] = StringComparer.Create( GroupCulture( script, stated ), ignoreCase: true );
            }
        }

        return listed
            .OrderBy( item => Rank( Of( term( item ) ) ) )
            .ThenBy( item => term( item ), Comparer<string>.Create( ( left, right ) => _groups[ Of( left ) ].Compare( left, right ) ) )
            .ThenBy( item => term( item ), StringComparer.Ordinal );
    }

    /// <summary>Whether two terms sorted by <see cref="Sorted{T}"/> are one term of the index.</summary>
    internal bool SameTerm( string left, string right ) =>
        Of( left ) == Of( right ) && _groups.TryGetValue( Of( left ), out var comparer ) && comparer.Compare( left, right ) == 0;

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

    /// <summary>The script of the first letter of a text.</summary>
    private static Script Of( string text )
    {
        foreach ( var character in text )
        {
            if ( !char.IsLetter( character ) )
                continue;

            return character switch
            {
                <= 'ɏ' or >= 'Ḁ' and <= 'ỿ' => Script.Latin,
                >= 'Ͱ' and <= 'Ͽ' or >= 'ἀ' and <= '῿' => Script.Greek,
                >= 'Ѐ' and <= 'ԯ' or >= 'ⷠ' and <= 'ⷿ' or >= 'Ꙁ' and <= 'ꚟ' => Script.Cyrillic,
                _ => Script.Other
            };
        }

        return Script.None;
    }
}
