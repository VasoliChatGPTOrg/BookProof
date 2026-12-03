using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

public sealed record ScriptFinding( string Word, SourceTextRange Range, string Scripts, string? Suggestion );

/// <summary>Reports mixed-script words and suggests only unambiguous lookalike substitutions.</summary>
public static partial class ScriptDiagnostics
{
    internal enum Script
    {
        Other, Latin, Cyrillic, Greek
    }

    private const string LatinLookalikes = "ABCEHKMOPTXYaceopxy";
    private const string CyrillicLookalikes = "АВСЕНКМОРТХУасеорху";

    private sealed record MixedWord( TypographyText Group, Match Word, Script[] Scripts );

    public static ImmutableArray<ScriptFinding> Inspect( string source, int anchor, int active, CancellationToken ct = default )
        => [ .. Findings( source, anchor, active, ct ).Select( entry =>
        {
            var ranges = entry.Group.Ranges( entry.Word.Index, entry.Word.Length );
            var span = new SourceTextRange( ranges[ 0 ].Offset, ranges[ ^ 1 ].Offset + ranges[ ^ 1 ].Length - ranges[ 0 ].Offset );
            var evidence = string.Join( " / ", entry.Scripts.Select( Tag ) );
            return new ScriptFinding( entry.Word.Value, span, evidence, Suggest( entry.Word.Value, Preferred( entry.Group.Language, entry.Word.Value ) ) );
        } ) ];

    public static SourceCleanupPreview PreviewConfusables( string source, int anchor, int active, CancellationToken ct = default )
    {
        var changes = new List<SourceCleanupChange>();
        foreach ( var ( group, word, _ ) in Findings( source, anchor, active, ct ) )
        {
            var preferred = Preferred( group.Language, word.Value );
            if ( Suggest( word.Value, preferred ) is not { } suggestion )
                continue;
            for ( var index = 0; index < word.Length; index ++ )
            {
                if ( suggestion[ index ] == word.Value[ index ] )
                    continue;
                var ranges = group.Ranges( word.Index + index, 1 );
                var description = ErrorText.Format( ErrorText.ConfusableScriptChange, word.Value, Tag( Of( word.Value[ index ] ) ), Tag( preferred ) );
                SourceTextTransform.Replace( source, ranges, suggestion[ index ].ToString(), description, changes );
            }
        }
        return SourceCleanupPreview.Apply( source, changes, ct );
    }

    private static IEnumerable<MixedWord> Findings( string source, int anchor, int active, CancellationToken ct )
    {
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            foreach ( Match word in Words().Matches( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( word.Value.Any( character => character == '_' || char.IsDigit( character ) ) )
                    continue;
                var scripts = word.Value.Where( char.IsLetter ).Select( Of ).Distinct().ToArray();
                if ( scripts.Length > 1 )
                {
                    yield return new( group, word, scripts );
                }
            }
        }
    }

    private static Script Preferred( string language, string word )
    {
        var parts = language.Split( '-' );
        if ( parts.Contains( "Latn", StringComparer.OrdinalIgnoreCase ) )
            return Script.Latin;
        if ( parts.Contains( "Cyrl", StringComparer.OrdinalIgnoreCase ) )
            return Script.Cyrillic;
        return parts[ 0 ].ToLowerInvariant() switch
        {
            "de" or "en" or "fr" or "es" or "it" or "hr" => Script.Latin,
            "ru" or "uk" or "bg" or "mk" => Script.Cyrillic,
            "" or "sr" => Majority( word ),
            _ => Script.Other
        };
    }

    private static Script Majority( string word )
    {
        var latin = word.Count( character => Of( character ) == Script.Latin );
        var cyrillic = word.Count( character => Of( character ) == Script.Cyrillic );
        return latin == cyrillic ? Script.Other : latin > cyrillic ? Script.Latin : Script.Cyrillic;
    }

    private static string? Suggest( string word, Script preferred )
    {
        if ( preferred is not ( Script.Latin or Script.Cyrillic ) )
            return null;
        var ( from, to ) = preferred == Script.Latin ? ( CyrillicLookalikes, LatinLookalikes ) : ( LatinLookalikes, CyrillicLookalikes );
        var result = word.ToCharArray();
        for ( var i = 0; i < result.Length; i ++ )
        {
            if ( !char.IsLetter( result[ i ] ) || Of( result[ i ] ) == preferred )
                continue;
            var position = from.IndexOf( result[ i ], StringComparison.Ordinal );
            if ( position < 0 )
                return null;
            result[ i ] = to[ position ];
        }
        return new( result );
    }

    internal static Script Of( char value ) => value switch
    {
        >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '\u00c0' and <= '\u024f' or >= '\u1e00' and <= '\u1eff' => Script.Latin,
        >= '\u0400' and <= '\u052f' or >= '\ua640' and <= '\ua69f' => Script.Cyrillic,
        >= '\u0370' and <= '\u03ff' or >= '\u1f00' and <= '\u1fff' => Script.Greek,
        _ => Script.Other
    };

    private static string Tag( Script script ) => script switch
    {
        Script.Latin => "Latn",
        Script.Cyrillic => "Cyrl",
        Script.Greek => "Grek",
        _ => "Zyyy"
    };

    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}_]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Words();
}
